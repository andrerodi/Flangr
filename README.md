# Flangr

[![CI](https://github.com/andrerodi/Flangr/actions/workflows/ci.yml/badge.svg?branch=master)](https://github.com/andrerodi/Flangr/actions/workflows/ci.yml)
[![codecov](https://codecov.io/gh/andrerodi/Flangr/branch/master/graph/badge.svg)](https://codecov.io/gh/andrerodi/Flangr)

Flangr is an industrial data gateway: it reads values from PLCs and machines (OPC UA) and
forwards them along routes to targets such as MQTT brokers. It runs as one .NET 10 web app with a Blazor UI, local
user accounts and SQLite storage.

## Install

On a Linux server with systemd:

1. **Install the [.NET 10 SDK](https://learn.microsoft.com/dotnet/core/install/linux)** with your distribution's
   package manager, so it is installed for all users: the service runs on it.
2. **Get Flangr and install it:**

   ```sh
   git clone https://github.com/andrerodi/Flangr.git
   cd Flangr
   dotnet publish src/AndRod.Flangr.Web -c Release -o publish
   sudo tools/deploy/install.sh publish
   ```

3. **Create the administrator:** open `https://<server>:5031`, continue past the browser's certificate warning,
   and enter the setup code from:

   ```sh
   sudo cat /var/lib/flangr/setup-code.txt
   ```

4. **Back up `/etc/flangr/dp-cert.pfx`** somewhere safe, apart from the server. Without it, the passwords Flangr
   stores (e.g. for PLCs) cannot be read again.

Open port 5031 (HTTPS) in the firewall. Port 5030 only redirects to it, and serves `/health`.

**Update** to a new version the same way:

```sh
cd Flangr
git pull
dotnet publish src/AndRod.Flangr.Web -c Release -o publish
sudo tools/deploy/install.sh publish
```

Settings, data and the certificate are kept. Logs: `journalctl -u flangr -f`. Telemetry, your own HTTPS
certificate, plugins and the rest: [tools/deploy/README.md](tools/deploy/README.md).

## Develop

`dotnet build AndRod.Flangr.slnx` and `dotnet test --solution AndRod.Flangr.slnx`.

## Plugins

Extras come as plugins, loaded at startup. This repo ships one: **Enterprise sign-in** (Active Directory and
OpenID Connect / SSO), in `src/AndRod.Flangr.EnterpriseSignIn`. Everything is free; nothing needs a license key.
How to install a plugin: [tools/deploy/README.md](tools/deploy/README.md#plugins).

## License

Flangr is licensed under the [Apache License 2.0](LICENSE). Third-party components and their licenses are listed in
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
