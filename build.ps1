$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
Add-Type -AssemblyName System.IO.Compression.FileSystem
$book=if(Test-Path -LiteralPath outputs){ Get-ChildItem outputs -Filter 'Worldwide Projector Catalog.xlsx' -Recurse | Select-Object -First 1 }
if($book){
    $zip=[IO.Compression.ZipFile]::OpenRead($book.FullName)
    try {
        $xml=[xml]::new()
        $xml.Load($zip.GetEntry('xl/worksheets/sheet1.xml').Open())
        $models=foreach($row in $xml.worksheet.sheetData.row){
            if([int]$row.r -ge 6 -and $row.c[0].v -and $row.c[1].v){
                "$($row.c[0].v)`t$($row.c[1].v)"
            }
        }
        if($models.Count -lt 1){throw "Check Models sheet format"}
        [IO.File]::WriteAllLines("$PSScriptRoot\models.tsv",[string[]]$models)
    } finally {$zip.Dispose()}
}
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /resource:models.tsv /out:ProjectorScanner.exe Scanner.cs
exit $LASTEXITCODE
