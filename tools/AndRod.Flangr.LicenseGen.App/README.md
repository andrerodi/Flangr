# License generator app

The license generator with buttons instead of commands: it makes the signing key pair and the customers' license
files, exactly like the `license-gen` console tool next to it (same library, same files).

It is a small local web app: it listens on `127.0.0.1` only, opens in your browser, and never talks to the network.
Closing the tab (or clicking **Quit**) stops it.

## Start it

Install it once into your app menu (Linux; needs the .NET 10 SDK):

```
tools/AndRod.Flangr.LicenseGen.App/install.sh
```

Then start **AndRod License Generator** from the app menu. Run the script again after pulling changes to update it;
`install.sh --uninstall` removes it (your keys and settings stay).

Without installing: `dotnet run --project tools/AndRod.Flangr.LicenseGen.App`.

## Use it

1. **Key folder**: enter the folder with `private.key` and `public.key` (e.g. on your USB stick). It is remembered.
2. **No keys yet?** Open **Key pair**, type a passphrase twice, click **Make key pair** (once, ever). The public key
   is shown with a copy button: it goes into the app (`LicensePublicKey`). Keep `private.key` and the passphrase
   offline; whoever has both can make licenses.
3. **New license**: customer, optional email, the installation ID the customer sends you (Settings > License in the
   app), the **Pro features** (checkboxes), **Updates included until** (the last day of updates), and your passphrase. **Create license** saves
   `<customer>-<date>.lic` to your downloads. Send it to the customer to upload under Settings > License.

The passphrase is never stored; only the key folder path is remembered (`~/.config/AndRod.Flangr/license-gen-app.json`).

Options: `--port 5299` for a fixed port, `--no-browser true` to not open the browser.
