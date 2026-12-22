function Assert-SingleFileBundle {
    param(
        [Parameter(Mandatory = $true)] [string]$Path,
        [Parameter(Mandatory = $true)] [string]$DotNet,
        [switch]$Client
    )

    $file = (Resolve-Path -LiteralPath $Path).Path
    if (-not ('Microsoft.NET.HostModel.AppHost.HostWriter' -as [type])) {
        $sdkVersion = & $DotNet --version
        if ($LASTEXITCODE -ne 0 -or !$sdkVersion) { throw "Failed to resolve a .NET SDK with $DotNet." }
        $sdkVersion = $sdkVersion.Trim()
        $hostModel = Join-Path (Split-Path -Parent $DotNet) "sdk\$sdkVersion\Microsoft.NET.HostModel.dll"
        if (!(Test-Path -LiteralPath $hostModel -PathType Leaf)) {
            throw "Missing SDK host model at $hostModel. Pass the dotnet.exe from a .NET SDK installation."
        }
        Add-Type -Path $hostModel
    }

    [long]$header = 0
    try {
        $isBundle = [Microsoft.NET.HostModel.AppHost.HostWriter]::IsBundle($file, [ref]$header)
    }
    catch {
        throw "Cannot read the .NET single-file bundle marker in $file. Use the WinX64SingleFile publish output."
    }
    if (!$isBundle -or $header -le 0) {
        throw "The EXE is a regular build apphost: $file. Use the WinX64SingleFile publish output."
    }

    # The .NET 8 host model uses bundle manifest 6.0. Read names and runtime configuration without executing the EXE.
    $reader = [IO.BinaryReader]::new([IO.File]::OpenRead($file))
    try {
        $stream = $reader.BaseStream
        if ($header -gt $stream.Length - 12) { throw "Invalid bundle manifest offset in $file." }
        $stream.Position = $header
        $major = $reader.ReadUInt32()
        $minor = $reader.ReadUInt32()
        $count = $reader.ReadInt32()
        if ($major -ne 6 -or $minor -ne 0 -or $count -lt 1 -or $count -gt 4096) {
            throw "Unsupported bundle manifest format in $file."
        }
        [void]$reader.ReadString()
        [void]$reader.ReadInt64()
        [void]$reader.ReadInt64()
        $runtimeOffset = $reader.ReadInt64()
        $runtimeLength = $reader.ReadInt64()
        [void]$reader.ReadUInt64()
        $embedded = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        for ($i = 0; $i -lt $count; $i++) {
            $offset = $reader.ReadInt64()
            $size = $reader.ReadInt64()
            $compressed = $reader.ReadInt64()
            [void]$reader.ReadByte()
            $name = $reader.ReadString()
            $storedSize = if ($compressed -gt 0) { $compressed } else { $size }
            if ($offset -le 0 -or $storedSize -lt 0 -or $offset -gt $header -or $storedSize -gt $header - $offset) {
                throw "Invalid embedded file entry in $file."
            }
            [void]$embedded.Add($name)
        }

        # CoreCLR and the JIT can be statically linked into singlefilehost rather than listed as DLL entries.
        $required = @('System.Private.CoreLib.dll', 'System.Windows.Forms.dll')
        if ($Client) { $required += 'SlimDX.dll' }
        foreach ($entry in $required) {
            if (!$embedded.Contains($entry)) { throw "Bundle $file is missing $entry." }
        }
        if ($runtimeOffset -le 0 -or $runtimeLength -le 0 -or $runtimeLength -gt 65536 -or
            $runtimeOffset -gt $header -or $runtimeLength -gt $header - $runtimeOffset) {
            throw "Invalid bundled runtime configuration in $file."
        }
        $stream.Position = $runtimeOffset
        $runtime = [Text.Encoding]::UTF8.GetString($reader.ReadBytes([int]$runtimeLength)) | ConvertFrom-Json
        $frameworks = @($runtime.runtimeOptions.includedFrameworks | ForEach-Object { $_.name })
        if ('Microsoft.NETCore.App' -notin $frameworks -or 'Microsoft.WindowsDesktop.App' -notin $frameworks) {
            throw "Bundle $file does not include both .NET and the Windows Desktop runtime."
        }
    }
    finally {
        $reader.Dispose()
    }
}
