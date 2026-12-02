<#
.SYNOPSIS
    Runs this day's solver, so the dotnet run commands do not have to be remembered.

.EXAMPLE
    .\run.ps1
    Default input, the one from [DefaultInput] on the solver.

.EXAMPLE
    .\run.ps1 test2
    One input, here test2.txt.

.EXAMPLE
    .\run.ps1 -Live
    The live input (downloaded when it is not there yet).

.EXAMPLE
    .\run.ps1 -All
    Every input that has an [Expected] attribute, with a summary at the end.

.EXAMPLE
    .\run.ps1 -Bench
    Benchmark on the live input.
#>
[CmdletBinding(DefaultParameterSetName = 'One')]
param(
    # input name without .txt, for example test2 or live
    [Parameter(Position = 0, ParameterSetName = 'One')]
    [string]$Name,

    [Parameter(Mandatory, ParameterSetName = 'Live')]
    [switch]$Live,

    [Parameter(Mandatory, ParameterSetName = 'All')]
    [switch]$All,

    [Parameter(Mandatory, ParameterSetName = 'Bench')]
    [switch]$Bench
)

$project = $PSScriptRoot

$arguments = @()
if ($Bench)     { $arguments += '--bench' }
elseif ($All)   { $arguments += '--input=all' }
elseif ($Live)  { $arguments += '--input=live' }
elseif ($Name)  { $arguments += "--input=$Name" }

# Run from the folder above the project, wherever the script was called from.
# BenchmarkDotNet then finds the project and keeps its results in one place for all days.
Push-Location (Split-Path $project -Parent)
try {
    if ($Bench) {
        # Windows Defender makes dotnet.exe open a file slowly until some other program has opened it once.
        # Reading the input here keeps that out of the benchmark of a solver that reads the file itself.
        $liveFile = Join-Path $project 'live.txt'
        if (Test-Path $liveFile) { $null = Get-Content $liveFile }
    }

    dotnet run --project $project -c Release -- @arguments
}
finally {
    Pop-Location
}

exit $LASTEXITCODE
