<#
.SYNOPSIS
    Prints the louis-rs version a louis_capi.dll reports (louis_version), or the one Cargo.lock resolves.
.EXAMPLE
    ./native/louis-capi/Get-LouisRsVersion.ps1 -Dll src/SharpLouis/LibLouis/louis_capi.dll
.EXAMPLE
    ./native/louis-capi/Get-LouisRsVersion.ps1 -Lock native/louis-capi/Cargo.lock
#>
[CmdletBinding(DefaultParameterSetName = 'Dll')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Dll')] [string] $Dll,
    [Parameter(Mandatory, ParameterSetName = 'Lock')] [string] $Lock
)
$ErrorActionPreference = 'Stop'

if ($PSCmdlet.ParameterSetName -eq 'Lock') {
    $match = [regex]::Match((Get-Content -Raw $Lock), 'name = "louis-rs"\r?\nversion = "([^"]+)"')
    if (-not $match.Success) { throw "No louis-rs package in $Lock" }
    return $match.Groups[1].Value
}

# Each call loads the DLL into this process, so run one DLL per PowerShell process.
$path = (Resolve-Path $Dll).Path
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class LouisCapiVersion {
    [DllImport(@"$path")] private static extern IntPtr louis_version();
    public static string Get() => Marshal.PtrToStringUTF8(louis_version());
}
"@
[LouisCapiVersion]::Get()
