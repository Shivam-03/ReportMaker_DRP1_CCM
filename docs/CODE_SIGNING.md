# Removing "Windows protected your PC" / "Unknown publisher"

Windows shows the blue SmartScreen box for any program that is **not digitally signed** or whose signature has no
download reputation yet. The *Publisher* line comes only from the digital signature – not from the program's
file details – so it can only say "Ropa Fiesta Electrical and Mechanical Equipment Installation LLC" after the exe is
signed with a code-signing certificate issued to that company.

## Options

| Option | Cost (approx.) | Publisher shown | SmartScreen warning |
|---|---|---|---|
| **OV code-signing certificate** (Sectigo, DigiCert, GlobalSign, SSL.com …) | USD 200–500 / year, on a USB token or cloud HSM | Ropa Fiesta … | Disappears once enough PCs have run the signed program (reputation builds over time) |
| **EV code-signing certificate** | USD 300–700 / year, USB token | Ropa Fiesta … | Same as OV today (Microsoft no longer gives EV instant reputation), stronger company verification |
| **Microsoft Trusted Signing** (Azure) | about USD 10 / month | Ropa Fiesta … | Reputation builds over time; needs an Azure account and company identity validation |
| **Only on the lab PC:** unblock the file | free | still "Unknown publisher" in file details | No warning on that PC: right-click `PelletTester.exe` → Properties → tick **Unblock** → OK |

The certificate authority checks the company (trade licence, address, phone). It is issued to
**Ropa Fiesta Electrical and Mechanical Equipment Installation LLC**; only you can order it.

## Signing a release

1. Install the Windows SDK "Signing Tools for Desktop Apps" (provides `signtool.exe`).
2. Build and sign:
   ```powershell
   .\publish.ps1 -CertThumbprint <thumbprint of the certificate>   # USB token / Windows certificate store
   # or
   .\publish.ps1 -PfxPath C:\certs\RopaFiesta.pfx                 # certificate file, asks for the password
   ```
   The script signs `PelletTester.exe` (SHA-256, with a time stamp so the signature stays valid after the
   certificate expires) and prints the signer.
3. Check: right-click `PelletTester.exe` → Properties → **Digital Signatures** shows Ropa Fiesta.

Never put the certificate or its password into the GitHub repository.
