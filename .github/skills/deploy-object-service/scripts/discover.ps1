[CmdletBinding()]
param(
	[string]$ConfigPath = '',
	[string]$SshHost = '',
	[string]$SshUser = '',
	[int]$SshPort = 0,
	[string]$SshKeyPath = '',
	[string]$SshHostKeyChecking = '',
	[string]$LegacySystemdUnit = '',
	[string]$RemoteDirectory = '',
	[string]$CloudflaredProcessName = '',
	[string]$CloudflaredConfigPath = '',
	[int]$ConnectTimeoutSeconds = 0
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'common.ps1')

$repositoryRoot = Get-ObjectEditorRepositoryRoot

$config = $null
if ([string]::IsNullOrWhiteSpace($ConfigPath)) {
	$defaultConfigPath = Join-Path $repositoryRoot '.deploy\objectservice.deployment.json'
	if (Test-Path -LiteralPath $defaultConfigPath -PathType Leaf) {
		$ConfigPath = $defaultConfigPath
	}
}
elseif (-not [System.IO.Path]::IsPathRooted($ConfigPath)) {
	$ConfigPath = Join-Path $repositoryRoot $ConfigPath
}

if (-not [string]::IsNullOrWhiteSpace($ConfigPath)) {
	Write-Host "Using deployment config: $ConfigPath"
	$config = Read-JsonConfigFile $ConfigPath
}

if (-not $PSBoundParameters.ContainsKey('SshHost')) {
	$SshHost = [string](Get-ConfigValue $config 'SshHost' '192.168.1.155')
}
if (-not $PSBoundParameters.ContainsKey('SshUser')) {
	$SshUser = [string](Get-ConfigValue $config 'SshUser' '')
}
if (-not $PSBoundParameters.ContainsKey('SshPort')) {
	$SshPort = [int](Get-ConfigValue $config 'SshPort' 22)
}
if (-not $PSBoundParameters.ContainsKey('SshKeyPath')) {
	$SshKeyPath = [string](Get-ConfigValue $config 'SshKeyPath' '')
}
if (-not $PSBoundParameters.ContainsKey('SshHostKeyChecking')) {
	$SshHostKeyChecking = [string](Get-ConfigValue $config 'SshHostKeyChecking' 'accept-new')
}
if (-not $PSBoundParameters.ContainsKey('LegacySystemdUnit')) {
	$LegacySystemdUnit = [string](Get-ConfigValue $config 'LegacySystemdUnit' 'objectservice.service')
}
if (-not $PSBoundParameters.ContainsKey('RemoteDirectory')) {
	$RemoteDirectory = [string](Get-ConfigValue $config 'RemoteDirectory' '/opt/objectservice')
}
if (-not $PSBoundParameters.ContainsKey('CloudflaredProcessName')) {
	$CloudflaredProcessName = [string](Get-ConfigValue $config 'CloudflaredProcessName' 'cloudflared')
}
if (-not $PSBoundParameters.ContainsKey('CloudflaredConfigPath')) {
	$CloudflaredConfigPath = [string](Get-ConfigValue $config 'CloudflaredConfigPath' '')
}
if (-not $PSBoundParameters.ContainsKey('ConnectTimeoutSeconds')) {
	$ConnectTimeoutSeconds = [int](Get-ConfigValue $config 'ConnectTimeoutSeconds' 10)
}

if ([string]::IsNullOrWhiteSpace($SshUser)) {
	throw "SshUser is required. Pass -SshUser or set SshUser in .deploy\objectservice.deployment.json."
}

Assert-NotPlaceholder 'SshHost' $SshHost
Assert-NotPlaceholder 'SshUser' $SshUser
Assert-NotPlaceholder 'RemoteDirectory' $RemoteDirectory
if ([string]::IsNullOrWhiteSpace($RemoteDirectory)) {
	throw "RemoteDirectory must not be empty."
}
if ([string]::IsNullOrWhiteSpace($CloudflaredProcessName)) {
	$CloudflaredProcessName = 'cloudflared'
}

$sshArguments = Get-SshArgumentList `
	-SshUser $SshUser `
	-SshHost $SshHost `
	-SshPort $SshPort `
	-SshKeyPath $SshKeyPath `
	-HostKeyChecking $SshHostKeyChecking `
	-ConnectTimeoutSeconds $ConnectTimeoutSeconds

$remoteScriptPath = Join-Path $PSScriptRoot 'discover-remote.sh'
$remoteScript = [System.IO.File]::ReadAllText($remoteScriptPath)

Write-Host "Running read-only discovery on $SshUser@$SshHost (no changes will be made)..."
$result = Invoke-SshRemoteScript `
	-SshArguments $sshArguments `
	-Script $remoteScript `
	-ScriptArguments @($LegacySystemdUnit, $RemoteDirectory, $CloudflaredProcessName, $CloudflaredConfigPath)

$result.Output | ForEach-Object { Write-Host $_ }

if ($result.ExitCode -ne 0) {
	throw "SSH discovery failed with exit code $($result.ExitCode). Check SSH access (user, key path, host key, authorized_keys) and passwordless sudo if UseSudo is true."
}

Write-Host ''
Write-Host 'Next steps:'
Write-Host '  1. Copy .github\skills\deploy-object-service\deployment.example.json to .deploy\objectservice.deployment.json.'
Write-Host '  2. Fill in SshUser, WebHostPort (from the cloudflared ingress target), HostDataDirectory, HostPaletteFile, and the legacy unit name.'
Write-Host '  3. Store deployment secrets locally: .\.github\skills\deploy-object-service\scripts\set-secrets.ps1 -GenerateJwtKey'
Write-Host '  4. Review pipeline steps: .\.github\skills\deploy-object-service\scripts\deploy.ps1 -ListSteps'
Write-Host '  5. Deploy after approving cutover: .\.github\skills\deploy-object-service\scripts\deploy.ps1 -ConfirmCutover'
