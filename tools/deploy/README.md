# Linux deployment

Samples for installing the Web host as a systemd service, and for choosing the telemetry backend of each
customer. For a local telemetry backend during development, see [`../telemetry`](../telemetry/README.md).

| File                          | Installed as                              |
|-------------------------------|-------------------------------------------|
| `install.sh`                  | run with `sudo`; installs the others      |
| `flangr.service`              | `/etc/systemd/system/flangr.service`      |
| `telemetry.env`               | `/etc/flangr/telemetry.env` (mode `0600`) |
| `https.env` (you create it)   | `/etc/flangr/https.env` (mode `0600`)     |
| `appsettings.Production.json` | `/opt/flangr/appsettings.Production.json` |

## Install

The steps are in the [main README](../../README.md#install). In short:

```sh
dotnet publish src/AndRod.Flangr.Web -c Release -o publish
sudo tools/deploy/install.sh publish
journalctl -u flangr -f
```

`install.sh` creates the `flangr` user, copies the app to `/opt/flangr`, installs and starts `flangr.service`,
and creates what is missing: the data protection certificate (below) and the sample `telemetry.env` and
`appsettings.Production.json`. Run it again the same way to **update**: it stops the service, replaces the app
and the service unit, and starts it again. Existing settings and the certificate are never overwritten. Put your
own changes to the service in a drop-in (`sudo systemctl edit flangr`), since `flangr.service` is replaced.

## Data protection certificate

Passwords and other secrets the app stores (e.g. a PLC's password) are encrypted with keys in
`/var/lib/flangr/dp-keys.db`, and those keys are encrypted with the certificate `/etc/flangr/dp-cert.pfx`. The
certificate sits apart from the data, so a copy of `/var/lib/flangr` or its backup reveals no secrets.

- `install.sh` creates it (owner `root:flangr`, mode `640`: the app may read it, not change it).
- **Back it up separately from the data.** Without it, every stored secret is lost.
- If it is missing while keys exist, `install.sh` and the app refuse to start: restore it from the backup. A new
  certificate cannot read the old keys.
- During development the app creates `.dev/dp-cert.pfx` itself on the first start.

## Telemetry backend

The app exports logs, metrics and traces over OTLP to whatever `OTEL_EXPORTER_OTLP_ENDPOINT` names, and
exports nothing without it. Each customer gets their own values, in either place:

- **`/etc/flangr/telemetry.env`** (recommended): survives app updates, and is the only place for the API key
  in `OTEL_EXPORTER_OTLP_HEADERS`, since only root can read it.
- **`/opt/flangr/appsettings.Production.json`**: the same keys as JSON, for settings that are not secret.
  It sits in the app folder, so do not delete it when replacing the app on an update.

Environment variables override `appsettings.Production.json`, which overrides `appsettings.json`.

Point the endpoint either at the customer's backend directly, if it accepts OTLP, or at an OpenTelemetry
Collector at the customer, which forwards to backends that do not, or to several at once.

If the endpoint or key is wrong the app keeps running and only the export fails, so check that telemetry
arrives in the backend after installing.

## Upgrade notes

Updating an installation from before the rename to **Flangr** (the service, user and folders were called `androd`):

```sh
sudo systemctl disable --now androd
sudo mv /opt/androd /opt/flangr
sudo mv /etc/androd /etc/flangr
sudo mv /var/lib/androd /var/lib/flangr
sudo sh -c 'cd /var/lib/flangr && for f in androd.db*; do mv "$f" "flangr${f#androd}"; done'
sudo usermod -l flangr androd && sudo groupmod -n flangr androd
sudo rm /etc/systemd/system/androd.service
sudo install -m 644 tools/deploy/flangr.service /etc/systemd/system/flangr.service
sudo systemctl daemon-reload
```

Then install the new version with `install.sh` (see Install).

- Stored passwords and secrets stay readable (their protection keys did not change).
- Everyone is signed out once and signs in again.
- Metric names changed from `androd.*` to `flangr.*` (in Prometheus `androd_*` to `flangr_*`): update dashboards
  and alerts.
- The OPC UA client now names itself `AndRod.Flangr`. If it creates a new client certificate, trust it again on
  each OPC UA server.

Updating an installation that ran before sign-in existed:

- **The app now serves HTTPS on port 5031.** Install the new `flangr.service` (it sets
  `ASPNETCORE_URLS=http://0.0.0.0:5030;https://0.0.0.0:5031`), then `sudo systemctl daemon-reload` and restart.
  Open port 5031 in the firewall.
- **Browsers warn about the certificate** until a real one is installed (see below). Without one the app creates
  a self-signed certificate, so the warning is expected, and users can continue past it.
- **Bookmarks:** `http://host:5030/...` still works, but redirects to `https://host:5031/...`. Update bookmarks
  and links to the HTTPS address.
- **`/health` stays on plain HTTP 5030** and needs no sign-in, so monitoring tools need no change.
- Everything else needs a sign-in. On the first start after the update, create the first administrator (see
  below).

Updating an installation that used Active Directory or OpenID Connect sign-in from before the Pro plugin:

- **Those settings are dropped by the update**, and the plugin starts with empty settings. To keep AD/OIDC
  sign-in, install the Enterprise sign-in plugin (see Plugins) and a Pro license, then enter the AD/OIDC settings
  again, secrets included, under **Settings → Enterprise sign-in**. Until then only local accounts can sign in.

## First start

When no enabled administrator exists, the app creates a one-time setup code at startup. Read it from the log or
from the data folder:

```sh
journalctl -u flangr | grep "Setup code"
sudo cat /var/lib/flangr/setup-code.txt
```

The log line reads `First start: no administrator exists. Setup code: XXXXX-XXXXX (also in <path>)`. Open the
app over HTTPS, enter the code, and create the administrator. The code works once, and the file is deleted after
that. The file is only readable by the `flangr` user and root. If the app restarts before an administrator
exists, a new code is created.

Then sign in and open **Settings → Users** to add people, and **Settings → Sign-in** for session limits.

## HTTPS certificate

The self-signed certificate is `/var/lib/flangr/https-selfsigned.pfx` (mode `0600`, valid for 5 years, created
again when it expires within 30 days). Its names are the host name, `localhost` and the IPv4 addresses the
machine had when the file was created.

- If the machine's IP address or host name changes, delete the file and restart: a new one is created.
- If the file is corrupt, the app does not start. Delete the file and restart.
- HSTS is only sent with a real certificate, never with the self-signed one, so a browser never gets stuck on a
  warning it cannot click through.

### Installing a customer certificate

Give the app a PFX file (certificate with its private key and chain) from the customer's IT:

```sh
sudo install -m 640 -o root -g flangr customer.pfx /etc/flangr/https.pfx
sudo install -m 600 -o root -g root /dev/null /etc/flangr/https.env
sudo -e /etc/flangr/https.env
```

Type these lines in the editor (the password then stays out of the shell history and the process list), save,
and restart. The file stays readable by root only, which is enough: systemd reads it, not the app.

```
Https__CertificatePath=/etc/flangr/https.pfx
Https__CertificatePassword=the-pfx-password
```

```sh
sudo systemctl restart flangr
```

Leave out the password line if the PFX has none. The same keys can go in `appsettings.Production.json` (section
`Https`), but keep the password in `https.env`. If the path is wrong the app does not start, and the log says
which file it looked for. The certificate must be renewed by hand: replace the file and restart.

If you change `Https:Port`, change the port in `ASPNETCORE_URLS` in `flangr.service` to match.

Behind a reverse proxy, list its IP address in `Https:KnownProxies` (plain addresses, no CIDR ranges), so the
original client address and scheme are trusted.

## License

The gateway is free and has no limits: any number of sources, targets and tags, and no banner or popups. Local
sign-in, data flow and configuration never depend on a license.

A **Pro license** unlocks Pro features: **Enterprise sign-in (Active Directory and SSO)** today, **Audit trail**
later. It also has an **updates until** date: Pro plugin versions built on or before that date keep working
forever. Newer versions need a renewed license.

Active Directory and SSO sign-in come with the Pro plugin; the gateway alone offers local accounts only.

### Installing a license

1. Sign in as an administrator and open **Settings → License**. The **installation ID** is shown there, with a
   copy button.
2. Send the installation ID to the vendor, who makes a `.lic` file for it (see
   [`license-gen`](../AndRod.Flangr.LicenseGen/README.md)).
3. Upload the `.lic` file on the same page (at most 64 KB). The page then shows the customer, the Pro features
   and the updates-until date.

The installation ID and the license are stored in the database, so:

- **Restoring a backup** keeps the ID, and the license keeps working.
- **A fresh install with a new database** gets a new ID and needs a new license.

License checks never use the network.

The vendor never ships or commits the private signing key: only the vendor makes licenses, with the tool in
[`tools/AndRod.Flangr.LicenseGen`](../AndRod.Flangr.LicenseGen/README.md).

## Plugins

Pro features and other extras come as plugins. The app loads them at startup from `/var/lib/flangr/plugins`
(the `plugins` folder beside the database, so updates that replace `/opt/flangr` keep it). To use another
folder, set `Plugins:Directory` (see `appsettings.Production.json`).

- Each plugin is one subfolder named like the plugin, holding `<Name>.dll` and its other files, e.g.
  `/var/lib/flangr/plugins/Acme.Pro/Acme.Pro.dll`. Copy the whole folder the vendor gives you.
- Restart the service after adding, updating or removing a plugin: `sudo systemctl restart flangr`.
- A plugin that is skipped or fails never stops the app. See why on **Settings → License** and in the log
  (`journalctl -u flangr | grep -i plugin`).
- A plugin must match the gateway's major.minor version (gateway 0.1.x takes plugins built for 0.1). A
  mismatched plugin is skipped with a message such as `Acme.Pro needs gateway 0.2; this is 0.1.`
- Plugins keep their own tables in the same database, so the database backup covers them.

## Locked out

If nobody can sign in as an administrator (password lost, account disabled), disable the administrators in the
database. The app then offers a new setup code at the next start, as on a first install.

Back up the database first:

```sh
sudo apt install sqlite3   # if it is not installed yet
sudo systemctl stop flangr
sudo cp /var/lib/flangr/flangr.db /var/lib/flangr/flangr.db.bak
sudo -u flangr sqlite3 /var/lib/flangr/flangr.db \
  "UPDATE AspNetUsers SET IsEnabled = 0 WHERE Role = 'Admin';"
sudo systemctl start flangr
journalctl -u flangr | grep "Setup code"
```

Enter the setup code and create a new administrator. The disabled accounts stay in **Settings → Users**, where
they can be enabled again or deleted. The database path is the `ConnectionStrings:App` setting, by default
`/var/lib/flangr/flangr.db`.
