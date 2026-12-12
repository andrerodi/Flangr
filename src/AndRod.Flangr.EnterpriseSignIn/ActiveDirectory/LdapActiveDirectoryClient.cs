using System.DirectoryServices.Protocols;
using System.Net;
using AndRod.Flangr.EnterpriseSignIn.Settings;
using Ardalis.Result;

namespace AndRod.Flangr.EnterpriseSignIn.ActiveDirectory;

/// <summary>
/// Signs users in against Active Directory: finds the user with the service account, checks the typed password with a
/// bind of its own, then reads the group membership. The blocking LDAP calls run on the thread pool. A singleton: it
/// keeps no state, every call opens (and disposes) its own connections.
/// </summary>
public sealed class LdapActiveDirectoryClient : IActiveDirectoryClient
{
    private const int InvalidCredentials = 49;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private static readonly string[] UserAttributes =
    [
        "distinguishedName",
        "sAMAccountName",
        "displayName",
        "userAccountControl",
        "msDS-User-Account-Control-Computed",
    ];

    /// <summary>What went wrong, as a message that is safe to show; never carries a password.</summary>
    private sealed class DirectoryProblem(string cause) : Exception(cause)
    {
        public string Cause { get; } = cause;
    }

    private sealed record FoundUser(
        string DistinguishedName,
        string UserName,
        string DisplayName,
        int UserAccountControl,
        int? Computed
    );

    public async Task<Result<DirectoryUser>> AuthenticateAsync(
        ActiveDirectorySettings settings,
        DirectoryUserName user,
        string password,
        CancellationToken ct
    )
    {
        ArgumentNullException.ThrowIfNull(settings);

        // An LDAP simple bind with an empty password is an anonymous bind, which "succeeds": never let one through.
        if (string.IsNullOrEmpty(password))
        {
            return Result.Unauthorized();
        }

        try
        {
            using LdapConnection service = await OpenAsync(settings, ct);
            await BindServiceAsync(service, settings, ct);

            IReadOnlyList<FoundUser> found = await RunAsync(() => FindUsers(service, settings, user), settings, ct);
            if (found.Count != 1)
            {
                // Unknown and ambiguous look the same as a wrong password: no user enumeration.
                return Result.Unauthorized();
            }

            FoundUser account = found[0];

            using (LdapConnection userConnection = await OpenAsync(settings, ct))
            {
                bool accepted = await RunAsync(() => TryBindUser(userConnection, account.DistinguishedName, password), settings, ct);
                if (!accepted)
                {
                    return Result.Unauthorized();
                }
            }

            // After the password check, so a disabled or locked account is only revealed to someone who knows the password.
            if (UserAccountControl.IsDisabledOrLocked(account.UserAccountControl, account.Computed))
            {
                return Result.Forbidden();
            }

            (IReadOnlySet<string> memberOf, IReadOnlyList<string> unresolved) = await RunAsync(
                () => ReadMembership(service, settings, account.DistinguishedName),
                settings,
                ct
            );

            return new DirectoryUser(account.UserName, account.DisplayName, memberOf, unresolved);
        }
        catch (DirectoryProblem problem)
        {
            return Result.Unavailable(problem.Cause);
        }
    }

    public async Task<Result<bool>> UserExistsAsync(
        ActiveDirectorySettings settings,
        DirectoryUserName user,
        CancellationToken ct
    )
    {
        ArgumentNullException.ThrowIfNull(settings);

        try
        {
            using LdapConnection service = await OpenAsync(settings, ct);
            await BindServiceAsync(service, settings, ct);

            IReadOnlyList<FoundUser> found = await RunAsync(() => FindUsers(service, settings, user), settings, ct);
            return found.Count == 1;
        }
        catch (DirectoryProblem problem)
        {
            return Result<bool>.Unavailable(problem.Cause);
        }
    }

    private static Task<T> RunAsync<T>(Func<T> work, ActiveDirectorySettings settings, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.Run(
            () =>
            {
                try
                {
                    return work();
                }
                catch (DirectoryProblem)
                {
                    throw;
                }
                catch (LdapException e) when (e.ErrorCode == InvalidCredentials)
                {
                    // Only a bind can mean "wrong password"; here the service account was refused the search.
                    throw new DirectoryProblem("The directory server refused the request.");
                }
                catch (LdapException e)
                {
                    throw Unavailable(e, settings);
                }
                catch (DirectoryOperationException)
                {
                    throw new DirectoryProblem("The directory could not complete the request.");
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    // No exception text: it could carry details we don't want in a message.
                    throw new DirectoryProblem("The directory request failed unexpectedly.");
                }
            },
            ct
        );
    }

    private static DirectoryProblem Unavailable(LdapException e, ActiveDirectorySettings settings) =>
        new(
            e.ErrorCode switch
            {
                81 or -1 => $"Could not reach the directory server {settings.Host}:{settings.Port}, or its certificate is not trusted.",
                85 => $"The directory server {settings.Host}:{settings.Port} did not answer in time.",
                _ => "The directory server returned an error.",
            }
        );

    private static async Task<LdapConnection> OpenAsync(ActiveDirectorySettings settings, CancellationToken ct)
    {
        LdapConnection connection = await Task.Run(
            () =>
            {
                var connection = new LdapConnection(new LdapDirectoryIdentifier(settings.Host, settings.Port))
                {
                    AuthType = AuthType.Basic,
                    Timeout = Timeout,
                };

                try
                {
                    connection.SessionOptions.ProtocolVersion = 3;
                    connection.SessionOptions.ReferralChasing = ReferralChasingOptions.None;
                    if (settings.Security == DirectorySecurity.Ldaps)
                    {
                        connection.SessionOptions.SecureSocketLayer = true;
                    }
                    else
                    {
                        connection.SessionOptions.StartTransportLayerSecurity(null);
                    }

                    return connection;
                }
                catch (Exception e) when (e is LdapException or DirectoryOperationException)
                {
                    connection.Dispose();
                    string cause = e is LdapException { ErrorCode: 81 or -1 }
                        ? $"Could not reach the directory server {settings.Host}:{settings.Port}, or its certificate is not trusted."
                        : "TLS negotiation failed, or the directory certificate is not trusted.";
                    throw new DirectoryProblem(cause);
                }
                catch (Exception e) when (e is not OperationCanceledException and not DirectoryProblem)
                {
                    connection.Dispose();
                    throw new DirectoryProblem("The directory connection failed unexpectedly.");
                }
            },
            ct
        );

        return connection;
    }

    private static async Task BindServiceAsync(LdapConnection service, ActiveDirectorySettings settings, CancellationToken ct)
    {
        // A blank service account or password would bind anonymously.
        if (string.IsNullOrWhiteSpace(settings.ServiceAccount) || settings.ServiceAccountPassword.IsEmpty)
        {
            throw new DirectoryProblem("The service account is not configured.");
        }

        await RunAsync(
            () =>
            {
                try
                {
                    service.Bind(new NetworkCredential(settings.ServiceAccount, settings.ServiceAccountPassword.Value));
                    return true;
                }
                catch (LdapException e) when (e.ErrorCode == InvalidCredentials)
                {
                    throw new DirectoryProblem("The service account could not sign in.");
                }
                catch (LdapException e) when (e.ErrorCode is 81 or -1)
                {
                    throw new DirectoryProblem($"Could not reach the directory server {settings.Host}:{settings.Port}, or its certificate is not trusted.");
                }
            },
            settings,
            ct
        );
    }

    private static bool TryBindUser(LdapConnection connection, string distinguishedName, string password)
    {
        try
        {
            connection.Bind(new NetworkCredential(distinguishedName, password));
            return true;
        }
        catch (LdapException e) when (e.ErrorCode == InvalidCredentials)
        {
            return false;
        }
    }

    private static IReadOnlyList<FoundUser> FindUsers(
        LdapConnection service,
        ActiveDirectorySettings settings,
        DirectoryUserName user
    )
    {
        string attribute = user.IsUserPrincipalName ? "userPrincipalName" : "sAMAccountName";
        string filter = $"(&(objectCategory=person)(objectClass=user)({attribute}={LdapFilter.Escape(user.Name)}))";

        var request = new SearchRequest(settings.SearchBase, filter, SearchScope.Subtree, UserAttributes);
        var response = (SearchResponse)service.SendRequest(request);

        List<FoundUser> found = [];
        foreach (SearchResultEntry entry in response.Entries)
        {
            string dn = ReadString(entry, "distinguishedName") ?? entry.DistinguishedName;
            string userName = ReadString(entry, "sAMAccountName") ?? user.Name;
            string displayName = ReadString(entry, "displayName") ?? userName;
            int.TryParse(ReadString(entry, "userAccountControl"), out int uac);
            int? computed = int.TryParse(ReadString(entry, "msDS-User-Account-Control-Computed"), out int c) ? c : null;

            found.Add(new FoundUser(dn, userName, displayName, uac, computed));
        }

        return found;
    }

    private static (IReadOnlySet<string> MemberOf, IReadOnlyList<string> Unresolved) ReadMembership(
        LdapConnection service,
        ActiveDirectorySettings settings,
        string userDn
    )
    {
        var tokenRequest = new SearchRequest(userDn, "(objectClass=*)", SearchScope.Base, "tokenGroups");
        var tokenResponse = (SearchResponse)service.SendRequest(tokenRequest);

        HashSet<string> userSids = [];
        foreach (SearchResultEntry entry in tokenResponse.Entries)
        {
            if (entry.Attributes["tokenGroups"] is not { } values)
            {
                continue;
            }

            foreach (object value in values.GetValues(typeof(byte[])))
            {
                userSids.Add(SidFormat.ToString((byte[])value));
            }
        }

        List<(string Group, IReadOnlyList<string> Sids)> hits = [];

        foreach (string group in settings.Mappings.Select(m => m.Group).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            string escaped = LdapFilter.Escape(group);
            var request = new SearchRequest(
                settings.SearchBase,
                $"(&(objectClass=group)(|(cn={escaped})(sAMAccountName={escaped})))",
                SearchScope.Subtree,
                "objectSid"
            );
            var response = (SearchResponse)service.SendRequest(request);

            List<string> sids = [];
            foreach (SearchResultEntry entry in response.Entries)
            {
                if (entry.Attributes["objectSid"]?.GetValues(typeof(byte[])) is [byte[] sid, ..])
                {
                    sids.Add(SidFormat.ToString(sid));
                }
            }

            hits.Add((group, sids));
        }

        return GroupResolution.Resolve(hits, userSids);
    }

    private static string? ReadString(SearchResultEntry entry, string attribute) =>
        entry.Attributes[attribute]?.GetValues(typeof(string)) is [string value, ..] ? value : null;
}
