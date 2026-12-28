[CmdletBinding()]
param(
	[string]$ConfigPath = '',
	[switch]$ConfirmCutover,
	[switch]$ListSteps,
	[switch]$PublishOnly,
	[switch]$SkipBuild,
	[switch]$NoClearCache,
	[switch]$KeepLocalEnv
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'common.ps1')

$repositoryRoot = Get-ObjectEditorRepositoryRoot
if ([string]::IsNullOrWhiteSpace($ConfigPath)) {
	$ConfigPath = Join-Path $repositoryRoot '.deploy\objectservice.deployment.json'
}
elseif (-not [System.IO.Path]::IsPathRooted($ConfigPath)) {
	$ConfigPath = Join-Path $repositoryRoot $ConfigPath
}

if (-not (Test-Path -LiteralPath $ConfigPath -PathType Leaf)) {
	throw "Deployment config not found: $ConfigPath`nCopy .github\skills\deploy-object-service\deployment.example.json to .deploy\objectservice.deployment.json and fill it in (run scripts\discover.ps1 first to collect values)."
}

$config = Read-JsonConfigFile $ConfigPath
Assert-AspireCliAvailable

$appHostPath = Join-Path $repositoryRoot 'src\Service\ObjectService.AppHost\ObjectService.AppHost.csproj'
if (-not (Test-Path -LiteralPath $appHostPath -PathType Leaf)) {
	throw "Aspire AppHost project not found: $appHostPath"
}

$deploymentKeys = @(
	'SshHost',
	'SshUser',
	'SshPort',
	'SshKeyPath',
	'SshHostKeyChecking',
	'UseSudo',
	'RemoteDirectory',
	'RemoteComposeProjectName',
	'WebHostPort',
	'ApiHostPort',
	'WebContainerPort',
	'ApiContainerPort',
	'LocalOutputPath',
	'ImageTag',
	'HostDataDirectory',
	'HostPaletteFile',
	'ContainerUser',
	'LegacySystemdUnit',
	'CutoverConfirmed',
	'CloudflaredRequired',
	'CloudflaredProcessName',
	'CloudflaredConfigPath',
	'PublicHealthUrl',
	'HealthTimeoutSeconds',
	'ConnectTimeoutSeconds',
	'MinimumFreeDiskMegabytes',
	'WebHealthPath',
	'ApiHealthPath',
	'EnableFileWatcher',
	'ShowScalar',
	'AdminEmail',
	'AdminUsername',
	'RestartPolicy'
)

$booleanKeys = @(
	'UseSudo',
	'CutoverConfirmed',
	'CloudflaredRequired',
	'EnableFileWatcher',
	'ShowScalar'
)

$integerKeys = @(
	'SshPort',
	'WebHostPort',
	'ApiHostPort',
	'WebContainerPort',
	'ApiContainerPort',
	'HealthTimeoutSeconds',
	'ConnectTimeoutSeconds',
	'MinimumFreeDiskMegabytes'
)

$savedEnvironment = @{}
$exitCode = 0
$localOutputDirectory = ''
$publishOutput = Join-Path $repositoryRoot 'artifacts\aspire-publish'

try {
	foreach ($property in $config.PSObject.Properties) {
		if ($property.Name.StartsWith('_')) {
			continue
		}

		if ($deploymentKeys -notcontains $property.Name) {
			throw "Unknown deployment config key '$($property.Name)'. Remove it or check the spelling against deployment.example.json."
		}

		if ($null -eq $property.Value) {
			continue
		}

		$stringValue = ''
		if ($booleanKeys -contains $property.Name) {
			if ($property.Value -isnot [bool]) {
				throw "Deployment:$($property.Name) must be true or false."
			}

			$stringValue = if ($property.Value) { 'true' } else { 'false' }
		}
		elseif ($integerKeys -contains $property.Name) {
			if (($property.Value -isnot [int]) -and ($property.Value -isnot [long])) {
				throw "Deployment:$($property.Name) must be an integer."
			}

			$intValue = [int]$property.Value
			if (($property.Value -is [long]) -and ([long]$intValue -ne [long]$property.Value)) {
				throw "Deployment:$($property.Name) is outside the supported integer range."
			}

			$stringValue = [string]$intValue
		}
		else {
			if ($property.Value -isnot [string]) {
				throw "Deployment:$($property.Name) must be a string."
			}

			$stringValue = [string]$property.Value
			if (-not [string]::IsNullOrEmpty($stringValue)) {
				Assert-NotPlaceholder $property.Name $stringValue
			}
		}

		Set-ProcessEnvironmentVariable -Name "Deployment__$($property.Name)" -Value $stringValue -Saved $savedEnvironment
	}

	$sshUser = [string](Get-ConfigValue $config 'SshUser' '')
	if ([string]::IsNullOrWhiteSpace($sshUser)) {
		throw "SshUser is required in $ConfigPath."
	}

	$webHostPort = 0
	$webHostPortProperty = $config.PSObject.Properties['WebHostPort']
	if ($null -ne $webHostPortProperty -and $null -ne $webHostPortProperty.Value) {
		$webHostPort = [int]$webHostPortProperty.Value
	}
	if ($webHostPort -lt 1 -or $webHostPort -gt 65535) {
		throw "WebHostPort must be set to the local port that the existing cloudflared ingress targets (run scripts\discover.ps1 to find it)."
	}

	$localOutputPath = [string](Get-ConfigValue $config 'LocalOutputPath' 'artifacts/aspire-deploy')
	$localOutputDirectory = Resolve-SafeRepositoryOutputDirectory -RepositoryRoot $repositoryRoot -RelativePath $localOutputPath

	if ($ConfirmCutover) {
		Set-ProcessEnvironmentVariable -Name 'Deployment__CutoverConfirmed' -Value 'true' -Saved $savedEnvironment
	}

	Set-ProcessEnvironmentVariable -Name 'ASPIRE_CONTAINER_RUNTIME' -Value 'ssh' -Saved $savedEnvironment

	if (-not $PublishOnly -and -not $ListSteps) {
		$secretChecks = @(
			@{ EnvironmentVariable = 'Parameters__jwt-key'; StoreKey = 'Parameters:jwt-key' },
			@{ EnvironmentVariable = 'Parameters__admin-password'; StoreKey = 'Parameters:admin-password' }
		)
		$missingSecrets = @()
		foreach ($check in $secretChecks) {
			$processValue = [Environment]::GetEnvironmentVariable($check.EnvironmentVariable, 'Process')
			if (-not [string]::IsNullOrEmpty($processValue)) {
				continue
			}

			if (-not (Test-AspireSecretStoreHasKey -AppHostPath $appHostPath -Environment 'Production' -Key $check.StoreKey)) {
				$missingSecrets += $check.StoreKey
			}
		}

		if ($missingSecrets.Count -gt 0) {
			throw ("Missing required deployment secret(s): " + ($missingSecrets -join ', ') + "`nRun .github\skills\deploy-object-service\scripts\set-secrets.ps1 (or set the Parameters__jwt-key / Parameters__admin-password environment variables) and retry.")
		}
	}

	if ($PublishOnly) {
		$aspireArguments = @(
			'publish',
			'--apphost', $appHostPath,
			'--environment', 'Production',
			'--output-path', $publishOutput,
			'--non-interactive',
			'--nologo')
		if ($SkipBuild) {
			$aspireArguments += '--no-build'
		}
	}
	else {
		$aspireArguments = @(
			'deploy',
			'--apphost', $appHostPath,
			'--environment', 'Production',
			'--non-interactive',
			'--nologo')
		if ($ListSteps) {
			$aspireArguments += '--list-steps'
		}
		else {
			if (-not $NoClearCache) {
				$aspireArguments += '--clear-cache'
			}
			if ($SkipBuild) {
				$aspireArguments += '--no-build'
			}
		}
	}

	Write-Host "Using deployment config: $ConfigPath"
	Write-Host "Running: aspire $($aspireArguments -join ' ')"
	& aspire @aspireArguments
	$exitCode = $LASTEXITCODE

	if ($exitCode -ne 0) {
		Write-Host ''
		Write-Host "Aspire command failed with exit code $exitCode." -ForegroundColor Red
		if (-not $ListSteps -and -not $PublishOnly) {
			Write-Host 'Do not add -ConfirmCutover until the failure has been diagnosed. The remote runtime rolls back on failed cutover/health checks.'
		}
	}
	elseif ($ListSteps) {
		Write-Host 'Listed Aspire deploy pipeline steps without contacting the server.'
	}
	elseif ($PublishOnly) {
		Write-Host "Published deployment artifacts to $publishOutput (nothing was deployed)."
	}
	else {
		Write-Host 'Aspire deploy completed successfully.'
	}
}
finally {
	if (-not $KeepLocalEnv -and -not [string]::IsNullOrWhiteSpace($localOutputDirectory)) {
		Remove-LocalAspireEnvironmentFiles -OutputDirectory $localOutputDirectory
	}
	Restore-ProcessEnvironmentVariables -Saved $savedEnvironment
}

exit $exitCode
