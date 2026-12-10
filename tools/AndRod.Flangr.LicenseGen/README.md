# license-gen

Vendor console tool: makes the license signing key pair and the customers' license files. It never uses the network.

Prefer buttons? The [license generator app](../AndRod.Flangr.LicenseGen.App/README.md) does the same with a form.

## Make the key pair (once)

```
dotnet run --project tools/AndRod.Flangr.LicenseGen -- keys --out <folder>
```

Asks for a passphrase twice (not echoed), writes `private.key` (encrypted with the passphrase) and `public.key`, and
prints the public key. The public key is embedded in the app (not secret). It refuses to overwrite existing keys.

Keep `private.key` and the passphrase **offline** (e.g. an encrypted USB stick or a password manager). Never put
them in the repository or on a server: whoever has both can make licenses.

## Make a license

```
dotnet run --project tools/AndRod.Flangr.LicenseGen -- create --key <private.key> --customer "ACME" \
  [--email info@acme.test] --installation <guid> --updates-until 2027-12-31 \
  --feature EnterpriseSignIn --out acme.lic
```

Asks for the passphrase (not echoed). `--feature` names a Pro feature (`EnterpriseSignIn`; repeat it for more).
`--updates-until` is the last day of updates: Pro plugin versions built on or before it keep working forever. Exit code 0 on success; 1 with a message on stderr for bad arguments or a wrong passphrase.

The customer finds the installation ID under **Settings > License** in the app and sends it to you; send the `.lic`
file back for them to upload there.
