using System.Text;

namespace AndRod.Flangr.EnterpriseSignIn.ActiveDirectory;

/// <summary>Escapes values for an LDAP search filter.</summary>
internal static class LdapFilter
{
    /// <summary>Escapes <c>\ * ( )</c> and NUL as RFC 4515 describes.</summary>
    public static string Escape(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        var builder = new StringBuilder(value.Length);
        foreach (char c in value)
        {
            switch (c)
            {
                case '\\':
                    builder.Append("\\5c");
                    break;
                case '*':
                    builder.Append("\\2a");
                    break;
                case '(':
                    builder.Append("\\28");
                    break;
                case ')':
                    builder.Append("\\29");
                    break;
                case '\0':
                    builder.Append("\\00");
                    break;
                default:
                    builder.Append(c);
                    break;
            }
        }

        return builder.ToString();
    }
}
