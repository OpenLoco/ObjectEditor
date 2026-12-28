Set-StrictMode -Version Latest

function Get-ObjectEditorRepositoryRoot {
	param([string]$StartPath = $PSScriptRoot)

	$directory = New-Object System.IO.DirectoryInfo([System.IO.Path]::GetFullPath($StartPath))
	while ($null -ne $directory) {
		if ((Test-Path -LiteralPath (Join-Path $directory.FullName 'ObjectEditor.slnx') -PathType Leaf) -or
			(Test-Path -LiteralPath (Join-Path $directory.FullName '.git'))) {
			return $directory.FullName
		}

		$directory = $directory.Parent
	}

	throw "Unable to locate the ObjectEditor repository root from '$StartPath'."
}

function Get-DefaultDeploymentConfigPath {
	return Join-Path (Get-ObjectEditorRepositoryRoot) '.deploy\objectservice.deployment.json'
}

function Read-JsonConfigFile {
	param([Parameter(Mandatory = $true)][string]$Path)

	if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
		throw "Configuration file not found: $Path"
	}

	$text = Get-Content -LiteralPath $Path -Raw -Encoding UTF8
	if ([string]::IsNullOrWhiteSpace($text)) {
		throw "Configuration file is empty: $Path"
	}

	try {
		$parsed = $text | ConvertFrom-Json
	}
	catch {
		throw "Invalid JSON in configuration file '$Path': $($_.Exception.Message)"
	}

	if ($null -eq $parsed -or $parsed -isnot [System.Management.Automation.PSCustomObject]) {
		throw "Configuration file '$Path' must contain a JSON object."
	}

	return $parsed
}

function Get-ConfigValue {
	param($Config, [Parameter(Mandatory = $true)][string]$Name, $Default = $null)

	if ($null -eq $Config) {
		return $Default
	}

	$property = $Config.PSObject.Properties[$Name]
	if ($null -eq $property -or $null -eq $property.Value) {
		return $Default
	}

	return $property.Value
}

function Assert-NotPlaceholder {
	param([Parameter(Mandatory = $true)][string]$Name, [AllowEmptyString()][string]$Value)

	if ($Value -match '(?i)(REPLACE_WITH|CHANGE_ME|YOUR_)') {
		throw "Configuration value '$Name' still contains a placeholder. Update $Name in the local deployment config."
	}
}

function ConvertTo-ShSingleQuoted {
	param([AllowEmptyString()][string]$Value)

	return "'" + $Value.Replace("'", "'\''") + "'"
}

function Assert-SshClientAvailable {
	if ($null -eq (Get-Command ssh -CommandType Application -ErrorAction SilentlyContinue)) {
		throw "OpenSSH client ('ssh') was not found on PATH. Install the Windows OpenSSH Client optional feature and retry."
	}
}

function Get-SshArgumentList {
	param(
		[Parameter(Mandatory = $true)][string]$SshUser,
		[Parameter(Mandatory = $true)][string]$SshHost,
		[int]$SshPort = 22,
		[string]$SshKeyPath = '',
		[string]$HostKeyChecking = 'accept-new',
		[int]$ConnectTimeoutSeconds = 10
	)

	if ($SshUser -notmatch '^[A-Za-z_][A-Za-z0-9_.-]{0,63}$') {
		throw "SshUser '$SshUser' is not a valid Linux user name."
	}

	if ($SshHost -notmatch '^[A-Za-z0-9](?:[A-Za-z0-9.-]*[A-Za-z0-9])?$') {
		throw "SshHost '$SshHost' is not a valid IP address or hostname."
	}

	if ($SshPort -lt 1 -or $SshPort -gt 65535) {
		throw "SshPort must be between 1 and 65535."
	}

	if ($HostKeyChecking -notin @('accept-new', 'yes')) {
		throw "SshHostKeyChecking must be 'accept-new' or 'yes'."
	}

	if (-not [string]::IsNullOrWhiteSpace($SshKeyPath) -and -not (Test-Path -LiteralPath $SshKeyPath -PathType Leaf)) {
		throw "SshKeyPath does not exist: $SshKeyPath"
	}

	Assert-SshClientAvailable

	$sshArguments = @()
	if (-not [string]::IsNullOrWhiteSpace($SshKeyPath)) {
		$sshArguments += @('-i', $SshKeyPath, '-o', 'IdentitiesOnly=yes')
	}

	$sshArguments += @(
		'-p', [string]$SshPort,
		'-o', 'BatchMode=yes',
		'-o', "ConnectTimeout=$ConnectTimeoutSeconds",
		'-o', "StrictHostKeyChecking=$HostKeyChecking",
		'-o', 'ServerAliveInterval=15',
		'-o', 'ServerAliveCountMax=4',
		"$SshUser@$SshHost")

	return $sshArguments
}

function Invoke-SshRemoteScript {
	param(
		[Parameter(Mandatory = $true)][string[]]$SshArguments,
		[Parameter(Mandatory = $true)][string]$Script,
		[string[]]$ScriptArguments = @()
	)

	$normalized = ($Script -replace "`r`n", "`n") -replace "`r", "`n"
	$encoded = [Convert]::ToBase64String([System.Text.Encoding]::UTF8.GetBytes($normalized))
	$remoteCommand = "echo $encoded | base64 -d | bash -s --"
	foreach ($argument in $ScriptArguments) {
		$remoteCommand += ' ' + (ConvertTo-ShSingleQuoted $argument)
	}

	$raw = & ssh @SshArguments $remoteCommand 2>&1
	$exitCode = $LASTEXITCODE
	$lines = @($raw | ForEach-Object { "$_" })

	return [pscustomobject]@{
		ExitCode = $exitCode
		Output = $lines
	}
}

function Write-RemoteFailureOutput {
	param($Result)

	foreach ($line in @($Result.Output | Select-Object -Last 60)) {
		Write-Host $line
	}
}

function Assert-AspireCliAvailable {
	if ($null -eq (Get-Command aspire -ErrorAction SilentlyContinue)) {
		throw "Aspire CLI ('aspire') was not found on PATH. Install the Aspire CLI (https://aspire.dev) and retry."
	}
}

# Only checks whether a parameter key is present. Raw `aspire secret list` output can contain
# secret values, so it must never be printed or logged.
function Test-AspireSecretStoreHasKey {
	param(
		[Parameter(Mandatory = $true)][string]$AppHostPath,
		[Parameter(Mandatory = $true)][string]$Environment,
		[Parameter(Mandatory = $true)][string]$Key
	)

	$raw = & aspire secret list --apphost $AppHostPath -e $Environment --non-interactive --nologo 2>&1
	$exitCode = $LASTEXITCODE
	if ($exitCode -ne 0) {
		return $false
	}

	$text = ($raw | Out-String)
	return $text.IndexOf($Key, [StringComparison]::OrdinalIgnoreCase) -ge 0
}

function Set-ProcessEnvironmentVariable {
	param(
		[Parameter(Mandatory = $true)][string]$Name,
		[AllowEmptyString()][string]$Value,
		[Parameter(Mandatory = $true)][hashtable]$Saved
	)

	if (-not $Saved.ContainsKey($Name)) {
		$Saved[$Name] = [Environment]::GetEnvironmentVariable($Name, 'Process')
	}

	[Environment]::SetEnvironmentVariable($Name, $Value, 'Process')
}

function Restore-ProcessEnvironmentVariables {
	param([Parameter(Mandatory = $true)][hashtable]$Saved)

	foreach ($name in $Saved.Keys) {
		[Environment]::SetEnvironmentVariable($Name, $Saved[$name], 'Process')
	}
}

function Resolve-SafeRepositoryOutputDirectory {
	param(
		[Parameter(Mandatory = $true)][string]$RepositoryRoot,
		[Parameter(Mandatory = $true)][string]$RelativePath
	)

	$normalized = $RelativePath.Replace('\', '/')
	if ([string]::IsNullOrWhiteSpace($normalized) -or
		[System.IO.Path]::IsPathRooted($RelativePath) -or
		$normalized.StartsWith('/') -or
		($normalized.Split('/') -contains '..')) {
		throw "LocalOutputPath must be a relative path inside the repository (for example 'artifacts/aspire-deploy')."
	}

	$fullPath = [System.IO.Path]::GetFullPath((Join-Path $RepositoryRoot $RelativePath))
	$rootPrefix = [System.IO.Path]::GetFullPath($RepositoryRoot).TrimEnd('\', '/') + [System.IO.Path]::DirectorySeparatorChar
	if (-not $fullPath.StartsWith($rootPrefix, [StringComparison]::OrdinalIgnoreCase)) {
		throw "LocalOutputPath resolves outside the repository."
	}

	return $fullPath
}

function Remove-LocalAspireEnvironmentFiles {
	param([AllowEmptyString()][string]$OutputDirectory)

	if ([string]::IsNullOrWhiteSpace($OutputDirectory) -or
		-not (Test-Path -LiteralPath $OutputDirectory -PathType Container)) {
		return
	}

	foreach ($name in @('.env.Production', '.env')) {
		$path = Join-Path $OutputDirectory $name
		if (Test-Path -LiteralPath $path -PathType Leaf) {
			Remove-Item -LiteralPath $path -Force -ErrorAction SilentlyContinue
		}
	}
}
