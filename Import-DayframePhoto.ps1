param(
    [Parameter(Mandatory = $true, Position = 0)]
    [string]$Path,
    [string]$PipeName,
    [switch]$NoStart
)

$ErrorActionPreference = 'Stop'
$item = Get-Item -LiteralPath $Path -ErrorAction Stop
if ($item.PSIsContainer) { throw 'Choose an image file, not a folder.' }
$imagePath = $item.FullName
if (-not $PipeName) {
    $session = [System.Diagnostics.Process]::GetCurrentProcess().SessionId
    $PipeName = "Dayframe.Import.v1.$session"
}

if (-not $NoStart) {
    $session = [System.Diagnostics.Process]::GetCurrentProcess().SessionId
    $running = @(Get-Process -Name Dayframe -ErrorAction SilentlyContinue | Where-Object { $_.SessionId -eq $session })
    if ($running.Count -eq 0) {
        $exe = Join-Path $PSScriptRoot 'Dayframe.exe'
        if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) { throw "Dayframe executable not found: $exe" }
        $result = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{ CommandLine = '"' + $exe + '"' }
        if ($result.ReturnValue -ne 0) { throw "Windows could not launch Dayframe (code $($result.ReturnValue))." }
    }
}

$pipe = [System.IO.Pipes.NamedPipeClientStream]::new('.', $PipeName, [System.IO.Pipes.PipeDirection]::InOut, [System.IO.Pipes.PipeOptions]::None)
try {
    try { $pipe.Connect(15000) }
    catch { throw 'Could not connect to Dayframe. Check that the updated app is running in this Windows session.' }
    $utf8 = [System.Text.UTF8Encoding]::new($false)
    $writer = [System.IO.StreamWriter]::new($pipe, $utf8, 4096, $true)
    $reader = [System.IO.StreamReader]::new($pipe, $utf8, $false, 4096, $true)
    try {
        $writer.AutoFlush = $true
        $writer.WriteLine((@{ Path = $imagePath } | ConvertTo-Json -Compress))
        $read = $reader.ReadLineAsync()
        if (-not $read.Wait(30000)) { throw 'Dayframe did not confirm the import in time. Check the library before retrying.' }
        $line = $read.Result
        if (-not $line) { throw 'Dayframe closed the connection without confirming the import. Check the library before retrying.' }
        $response = $line | ConvertFrom-Json
        if (-not $response.Success) { throw "Dayframe could not import the image: $($response.Error)" }
        [pscustomobject]@{ Success = $true; SlideId = $response.SlideId; Image = $imagePath } | ConvertTo-Json -Compress
    }
    finally { $reader.Dispose(); $writer.Dispose() }
}
finally { $pipe.Dispose() }
