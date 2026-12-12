#!/usr/bin/env bash
# Installs or updates the Flangr gateway as a systemd service. See README.md.
#
#   dotnet publish src/AndRod.Flangr.Web -c Release -o publish
#   sudo tools/deploy/install.sh publish
#
# Safe to run again for an update: it replaces the app and the service unit, and creates only what is missing.
# Existing settings, the telemetry file and the data protection certificate are never overwritten.
set -euo pipefail

APP_USER=flangr
APP_DIR=/opt/flangr
CONFIG_DIR=/etc/flangr
DATA_DIR=/var/lib/flangr
DP_CERT=$CONFIG_DIR/dp-cert.pfx
DP_KEYS=$DATA_DIR/dp-keys.db
SERVICE=/etc/systemd/system/flangr.service

here=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)

fail() {
    echo "install.sh: $*" >&2
    exit 1
}

[[ $# -eq 1 ]] || fail "usage: sudo $0 <publish folder>"
publish=$1
[[ $EUID -eq 0 ]] || fail "run as root: sudo $0 $publish"
[[ -x $publish/AndRod.Flangr.Web ]] || fail "'$publish' is not a published app (no AndRod.Flangr.Web in it)"
command -v openssl >/dev/null || fail "openssl is required to create the data protection certificate"

if ! id "$APP_USER" &>/dev/null; then
    useradd --system --no-create-home --shell /usr/sbin/nologin "$APP_USER"
    echo "Created user $APP_USER."
fi

install -d -m 755 "$APP_DIR"
install -d -m 755 "$CONFIG_DIR"

# The certificate that encrypts the data protection keys, i.e. every stored secret. It sits in /etc/flangr, apart
# from the data in /var/lib/flangr, so a copied data folder or backup reveals nothing. The app may read it, not
# change it.
if [[ ! -e $DP_CERT ]]; then
    if [[ -s $DP_KEYS ]]; then
        fail "$DP_CERT is missing, but $DP_KEYS holds keys encrypted with it. Restore the certificate from a backup:
a new one cannot read those keys, so every stored secret would be lost."
    fi

    work=$(mktemp -d)
    trap 'rm -rf "$work"' EXIT
    (
        umask 077
        openssl req -x509 -newkey rsa:3072 -sha256 -days 36500 -nodes -subj "/CN=Flangr Data Protection" \
            -keyout "$work/key.pem" -out "$work/cert.pem" 2>/dev/null
        openssl pkcs12 -export -inkey "$work/key.pem" -in "$work/cert.pem" -out "$work/dp-cert.pfx" -passout pass:
    )
    install -m 640 -o root -g "$APP_USER" "$work/dp-cert.pfx" "$DP_CERT"
    echo "Created $DP_CERT. Back it up somewhere safe: without it, stored secrets cannot be read."
fi

if [[ ! -e $CONFIG_DIR/telemetry.env ]]; then
    install -m 600 -o root -g root "$here/telemetry.env" "$CONFIG_DIR/telemetry.env"
    echo "Installed the sample $CONFIG_DIR/telemetry.env: edit it, or delete it to export no telemetry."
fi

if systemctl is-active --quiet flangr; then
    systemctl stop flangr
fi

cp -r "$publish/." "$APP_DIR/"
if [[ ! -e $APP_DIR/appsettings.Production.json ]]; then
    install -m 644 "$here/appsettings.Production.json" "$APP_DIR/appsettings.Production.json"
    echo "Installed the sample $APP_DIR/appsettings.Production.json: edit it for this installation."
fi

# Older versions kept the setup code in a file; it is in the database now.
rm -f "$DATA_DIR/setup-code.txt"

install -m 644 "$here/flangr.service" "$SERVICE"
systemctl daemon-reload
systemctl enable --now flangr

# On a fresh install the app logs a one-time setup code for the first administrator: wait for the start to finish
# and show it here, so nobody has to look for it.
invocation=$(systemctl show -p InvocationID --value flangr)
app_log() { journalctl -q -o cat _SYSTEMD_INVOCATION_ID="$invocation"; }
setup_code=""
for _ in $(seq 60); do
    log=$(app_log)
    setup_code=$(grep -o 'Setup code: [A-Z0-9-]*' <<<"$log" | head -n 1 | cut -d' ' -f3)
    if [[ -n $setup_code ]] || grep -q -e 'Application started' -e 'no administrator exists' <<<"$log"; then
        break
    fi
    if systemctl is-failed --quiet flangr; then
        fail "Flangr did not start. See the log: journalctl -u flangr -e"
    fi
    sleep 1
done

echo "Flangr is running. Open https://$(hostname -f 2>/dev/null || hostname):5031"
if [[ -n $setup_code ]]; then
    echo
    echo "    Setup code: $setup_code"
    echo
    echo "Enter it on the first visit to create the administrator. It works once."
elif grep -q 'no administrator exists' <<<"$(app_log)"; then
    echo "No administrator exists yet. The setup code was shown when it was created: journalctl -u flangr | grep 'Setup code:'"
fi
echo "Follow the log with: journalctl -u flangr -f"
