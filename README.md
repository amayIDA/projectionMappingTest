# Projector Scanner

A portable Windows utility for identifying active HDMI, DisplayPort and other display outputs.

[Download ProjectorScanner.exe](https://github.com/amayIDA/projectionMappingTest/raw/refs/heads/main/ProjectorScanner.exe) and run it on Windows. The model catalog is embedded. No network connection is required.

## Identify a projector

1. Connect the projector and activate it in Windows with **Win + P**.
2. Find the HDMI entry. The list refreshes every 3.5 seconds, or you can click **Scan now**.
3. Click **Identify** for a three-second label on the selected desktop. Mirrored displays share a label. Use Extend to distinguish them.

Windows supplies the display name, hardware ID and connection type. The app also reads serial information from EDID when available. A possible projector match means the normalized name matches a catalog entry. Generic names, duplicate serial numbers and HDMI switches or splitters can prevent exact identification. An unmatched device may still be a projector.

## Build from source

On 64-bit Windows with .NET Framework 4.x and PowerShell, run the following from the project directory.

~~~powershell
.\build.ps1
~~~

The build embeds models.tsv. If a local Worldwide Projector Catalog.xlsx is present under outputs, the build refreshes the catalog from the first worksheet using the original workbook layout.

## Save a report

~~~powershell
.\ProjectorScanner.exe --report scan.txt | Out-Null
~~~

This overwrites the specified file. Reports can contain device serial numbers.
