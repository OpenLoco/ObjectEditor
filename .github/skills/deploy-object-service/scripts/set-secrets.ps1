[CmdletBinding()]
param(
	[string]$AppHostPath = '',
	[string]$Environment = 'Production',
	[switch]$GenerateJwtKey,
	[switch]$SkipJwtKey,
	[switch]$SkipAdminPassword,
	[switch]$NonInteractive,
	[switch]$Delete
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'common.ps1')

$repositoryRoot = Get-ObjectEditorRepositoryRoot
if ([string]::IsNullOrWhiteSpace($AppHostPath)) {
	$AppHostPath = Join-Path $repositoryRoot 'src\Service\ObjectService.AppHost\ObjectService.AppHost.csproj'
}
elseif (-not [System.IO.Path]::IsPathRooted($AppHostPath)) {
	$AppHostPath = Join-Path $repositoryRoot $AppHostPath
}

if (-not (Test-Path -LiteralPath $AppHostPath -PathType Leaf)) {
	throw "Aspire AppHost project not found: $AppHostPath"
}
if ([string]::IsNullOrWhiteSpace($Environment)) {
	throw "Environment must not be empty."
}

Assert-AspireCliAvailable

function Read-SecretSecure {
	param([Parameter(Mandatory = $true)][string]$Prompt)

	$secure = Read-Host -Prompt $Prompt -AsSecureString
	$pointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
	try {
		return [Runtime.InteropServices.Marshal]::PtrToStringUni($pointer)
	}
	finally {
		[Runtime.InteropServices.Marshal]::ZeroFreeBSTR($pointer)
	}
}

function Assert-DeploymentValueQuoting {
	param(
		[Parameter(Mandatory = $true)][AllowEmptyString()][string]$Value,
		[Parameter(Mandatory = $true)][string]$Name
	)

	if ($Value -match "[\r\n\0]") {
		throw "$Name must not contain line breaks or NUL characters."
	}

	if (($Value -notmatch '^[A-Za-z0-9@%+=:,./_-]+$') -and ($Value.Contains("'") -or $Value.Contains('\'))) {
		throw "$Name contains characters that cannot be safely placed in the deployment environment file. Use only letters, digits, and '@%+=:,./_-' (quotes and backslashes are not supported)."
	}
}

function Assert-JwtKey {
	param([Parameter(Mandatory = $true)][AllowEmptyString()][string]$Value)

	if ($Value.Length -lt 32 -or $Value.Length -gt 4096) {
		throw 'JWT key must be between 32 and 4096 characters long.'
	}

	Assert-DeploymentValueQuoting -Value $Value -Name 'JWT key'
}

function Assert-AdminPassword {
	param([Parameter(Mandatory = $true)][AllowEmptyString()][string]$Value)

	if ($Value.Length -lt 12) {
		throw 'Admin password must be at least 12 characters long.'
	}

	if ($Value -notmatch '[0-9]') {
		throw 'Admin password must contain at least one digit.'
	}

	if ($Value -notmatch '[a-z]') {
		throw 'Admin password must contain at least one lowercase letter.'
	}

	if ($Value -notmatch '[A-Z]') {
		throw 'Admin password must contain at least one uppercase letter.'
	}

	$hasNonAlphanumeric = $false
	foreach ($character in $Value.ToCharArray()) {
		if (-not [char]::IsLetterOrDigit($character)) {
			$hasNonAlphanumeric = $true
			break
		}
	}

	if (-not $hasNonAlphanumeric) {
		throw 'Admin password must contain at least one non-alphanumeric character.'
	}

	Assert-DeploymentValueQuoting -Value $Value -Name 'Admin password'
}

function Set-AspireSecretValue {
	param(
		[Parameter(Mandatory = $true)][string]$Key,
		[Parameter(Mandatory = $true)][AllowEmptyString()][string]$Value
	)

	$temporaryVariable = 'OBJECTEDITOR_ASPIRE_SECRET_TEMP'
	$previousValue = [Environment]::GetEnvironmentVariable($temporaryVariable, 'Process')
	try {
		[Environment]::SetEnvironmentVariable($temporaryVariable, $Value, 'Process')
		& aspire secret set $Key --apphost $AppHostPath -e $Environment --envvar $temporaryVariable --non-interactive --nologo
		if ($LASTEXITCODE -ne 0) {
			throw "Failed to set secret '$Key' in the Aspire secret store (exit code $LASTEXITCODE)."
		}
	}
	finally {
		[Environment]::SetEnvironmentVariable($temporaryVariable, $previousValue, 'Process')
	}
}

if ($Delete) {
	foreach ($key in @('Parameters:jwt-key', 'Parameters:admin-password')) {
		& aspire secret delete $key --apphost $AppHostPath -e $Environment --non-interactive --nologo
		if ($LASTEXITCODE -ne 0) {
			Write-Host "Secret '$key' was not deleted (it may not exist in environment '$Environment')."
		}
		else {
			Write-Host "Deleted secret '$key' from environment '$Environment'."
		}
	}
	return
}

if ($SkipJwtKey -and $SkipAdminPassword) {
	throw 'Both -SkipJwtKey and -SkipAdminPassword were specified; nothing to do.'
}

$jwtKey = ''
$adminPassword = ''
try {
	if (-not $SkipJwtKey) {
		$generatedJwtKey = $false
		if (-not [string]::IsNullOrEmpty($env:OBJECTSERVICE_JWT_KEY)) {
			$jwtKey = $env:OBJECTSERVICE_JWT_KEY
		}
		elseif ($GenerateJwtKey) {
			$bytes = New-Object byte[] 48
			$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
			try {
				$rng.GetBytes($bytes)
			}
			finally {
				$rng.Dispose()
			}
			$jwtKey = [Convert]::ToBase64String($bytes)
			$generatedJwtKey = $true
		}
		elseif ($NonInteractive) {
			throw 'JWT key is not set. Set OBJECTSERVICE_JWT_KEY or pass -GenerateJwtKey.'
		}
		else {
			$jwtKey = Read-SecretSecure 'Enter JWT key (32-4096 characters, hidden): '
		}

		Assert-JwtKey $jwtKey
		Set-AspireSecretValue -Key 'Parameters:jwt-key' -Value $jwtKey
		if ($generatedJwtKey) {
			Write-Host "Configured 'Parameters:jwt-key' in the Aspire secret store (generated a new key)."
		}
		else {
			Write-Host "Configured 'Parameters:jwt-key' in the Aspire secret store."
		}
		$jwtKey = ''
	}

	if (-not $SkipAdminPassword) {
		if (-not [string]::IsNullOrEmpty($env:OBJECTSERVICE_ADMIN_PASSWORD)) {
			$adminPassword = $env:OBJECTSERVICE_ADMIN_PASSWORD
		}
		elseif ($NonInteractive) {
			throw 'Admin password is not set. Set OBJECTSERVICE_ADMIN_PASSWORD.'
		}
		else {
			$first = Read-SecretSecure 'Enter admin password (min 12 chars, upper/lower/digit/symbol, hidden): '
			$second = Read-SecretSecure 'Confirm admin password: '
			if ($first -cne $second) {
				throw 'Admin passwords did not match.'
			}
			$adminPassword = $first
			$first = ''
			$second = ''
		}

		Assert-AdminPassword $adminPassword
		Set-AspireSecretValue -Key 'Parameters:admin-password' -Value $adminPassword
		Write-Host "Configured 'Parameters:admin-password' in the Aspire secret store."
		$adminPassword = ''
	}
}
finally {
	$jwtKey = ''
	$adminPassword = ''
}
