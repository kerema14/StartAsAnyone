<#
.SYNOPSIS
    Builds the mod and publishes it to Nexus Mods, the Steam Workshop and GitHub from this PC.

.DESCRIPTION
    Without -Publish it only builds, checks and zips, and says what it would do.

    The version comes from the csproj, the game version from supported-game-versions.txt and the
    notes from CHANGELOG.md. The page texts are nexus_page_description.bbcode and
    steam_page_description.bbcode; edits made on the websites get overwritten by them.

    No credentials leave this PC except to the site they belong to:
      Nexus   the API key in .env (gitignored), sent only to api.nexusmods.com
      Steam   nothing stored, the running Steam client does the upload
      GitHub  the login the gh command already has

    Every target can be run again after a failure. Nexus and GitHub are skipped when they already
    have the version, Steam is updated in place.

.EXAMPLE
    powershell -File tools/release.ps1
    powershell -File tools/release.ps1 -Publish
    powershell -File tools/release.ps1 -Publish -Target Steam -Screenshots
#>
[CmdletBinding()]
param(
    # Any of Nexus, Steam, GitHub, separated by commas.
    [string[]] $Target = @('Nexus', 'Steam', 'GitHub'),

    [switch] $Publish,

    # Make the Workshop item. Needed once; it starts out private.
    [switch] $CreateSteamItem,

    # Also replace the preview image and the screenshots on Steam. Nexus has no way to upload
    # images from a script.
    [switch] $Screenshots
)

$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

# https://www.nexusmods.com/mountandblade2bannerlord/mods/8308 and the file on it that every
# release has been a new version of.
$nexusModId = '13632226205812'
$nexusFileId = '2709385'
$harmonySteamId = 2859188632

$moduleId = 'StartAsAnyone'
$repo = Split-Path -Parent $PSScriptRoot
$steamIdFile = Join-Path $PSScriptRoot 'steam-item-id.txt'
$previewImage = Join-Path $repo 'modpage\steam-preview.jpg'
$screenshotFolders = @((Join-Path $repo 'modpage\screenshots'), (Join-Path $repo 'modpage\campaign-shots'))
$nexusText = Join-Path $repo 'nexus_page_description.bbcode'
$steamText = Join-Path $repo 'steam_page_description.bbcode'

# powershell -File hands over "Nexus,Steam" as one string.
$Target = @($Target | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
foreach ($name in $Target) {
    if ($name -notin 'Nexus', 'Steam', 'GitHub') { throw "Unknown target '$name'. Use Nexus, Steam or GitHub." }
}

function Write-Step([string] $text) { Write-Host "==> $text" -ForegroundColor Cyan }
function Read-Utf8([string] $path) { [IO.File]::ReadAllText($path).Replace("`r`n", "`n") }
function Write-Utf8([string] $path, [string] $text) { [IO.File]::WriteAllText($path, $text) }

# A problem stops a real release but only gets reported in a dry run.
function Assert-Ready([bool] $ok, [string] $problem) {
    if ($ok) { return }
    if ($Publish) { throw $problem }
    Write-Warning $problem
}

# --- what is being released --------------------------------------------------

$version = ([xml](Read-Utf8 (Join-Path $repo 'Start As Anyone.csproj'))).SelectSingleNode('//Version').InnerText.Trim()
$gameVersion = (Read-Utf8 (Join-Path $repo 'supported-game-versions.txt')).Trim().Split("`n")[0].Trim().TrimStart('v')
$tag = "v$version"

$changelog = Read-Utf8 (Join-Path $repo 'CHANGELOG.md')
$section = [regex]::Match($changelog, "(?ms)^## $([regex]::Escape($version))[ \t]*\n(.*?)(?=^## |\z)")
$notes = $section.Groups[1].Value.Trim()
if (-not $notes) { throw "CHANGELOG.md has no '## $version' section." }
$noteLines = @($notes -split "`n" | ForEach-Object { $_ -replace '^\s*-\s*', '' } | Where-Object { $_.Trim() })

Write-Step "Start as Anyone $version for Bannerlord $gameVersion"
if (-not $Publish) { Write-Host '    dry run, nothing gets published' -ForegroundColor Yellow }

foreach ($text in $nexusText, $steamText) {
    Assert-Ready ((Read-Utf8 $text).Contains($gameVersion)) "$(Split-Path -Leaf $text) does not mention $gameVersion."
}

$dirty = & git -C $repo status --porcelain
Assert-Ready (-not $dirty) 'There are uncommitted changes, so the release would not match any commit.'
$commit = (& git -C $repo rev-parse HEAD).Trim()
if ($Target -contains 'GitHub') {
    & git -C $repo fetch --quiet origin main
    if ($LASTEXITCODE -ne 0) { throw 'git fetch failed.' }
    & git -C $repo merge-base --is-ancestor $commit origin/main
    Assert-Ready ($LASTEXITCODE -eq 0) 'The current commit is not on origin/main yet. Push it first.'
}

# --- build --------------------------------------------------------------------

Write-Step 'building'
# Never the copy in the game's Modules folder: that one is usually a Debug build with the
# capture harness in it.
$stage = Join-Path $repo 'bin\publish'
if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
New-Item -ItemType Directory -Path $stage | Out-Null
& dotnet build (Join-Path $repo 'Start As Anyone.csproj') -c Release "-p:GameFolder=$stage" -v quiet -nologo -clp:ErrorsOnly
if ($LASTEXITCODE -ne 0) { throw "build failed (exit $LASTEXITCODE)" }

$module = Join-Path $stage "Modules\$moduleId"
Get-ChildItem -LiteralPath $module -Recurse -Filter '*.pdb' | Remove-Item -Force

$subModule = Read-Utf8 (Join-Path $module 'SubModule.xml')
if ($subModule -match '\$\w+\$') { throw "SubModule.xml still has the placeholder $($Matches[0])." }
if ($subModule -notmatch [regex]::Escape("<Version value=`"v$version`"")) { throw "SubModule.xml does not say v$version." }
$dllName = ([xml]$subModule.TrimStart([char]0xFEFF)).SelectSingleNode('//DLLName').GetAttribute('value')
foreach ($platform in 'Win64_Shipping_Client', 'Gaming.Desktop.x64_Shipping_Client') {
    $dll = Join-Path $module "bin\$platform\$dllName"
    if (-not (Test-Path -LiteralPath $dll)) { throw "Missing $dll" }
    if ([Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($dll)).Contains('CaptureDirector')) {
        throw "The capture harness is in $dll"
    }
}

Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$zip = Join-Path $stage "$moduleId-v$version.zip"
$archive = [IO.Compression.ZipFile]::Open($zip, 'Create')
try {
    # By hand, because Windows PowerShell's own zipping writes backslashes into the paths.
    foreach ($file in Get-ChildItem -LiteralPath $module -Recurse -File) {
        $entry = "$moduleId/" + $file.FullName.Substring($module.Length + 1).Replace('\', '/')
        [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file.FullName, $entry) | Out-Null
    }
}
finally { $archive.Dispose() }
Write-Host "    $zip ($([math]::Round((Get-Item -LiteralPath $zip).Length / 1KB)) KB)"

# --- Nexus Mods ---------------------------------------------------------------

# Follows Nexus Mods' own uploader, which only runs as a GitHub Action:
# https://github.com/Nexus-Mods/upload-action/blob/main/src/index.ts

function Get-NexusKey {
    $envFile = Join-Path $repo '.env'
    if (Test-Path -LiteralPath $envFile) {
        foreach ($line in (Read-Utf8 $envFile) -split "`n") {
            if ($line -match '^\s*NEXUS_PERSONAL_API_KEY\s*=\s*(.+?)\s*$') { return $Matches[1].Trim('"', "'") }
        }
    }
    throw 'No NEXUS_PERSONAL_API_KEY in .env. Make a key at https://www.nexusmods.com/settings/api-keys'
}

function Invoke-Web([hashtable] $request, [string] $what) {
    try { Invoke-WebRequest @request -UseBasicParsing -UserAgent 'release-script/1.0' }
    catch {
        $detail = $_.ErrorDetails.Message
        if (-not $detail) { $detail = $_.Exception.Message }
        throw "$what failed: $detail"
    }
}

# Nexus often answers with a 500 for no reason, and the same request works a moment later. Give
# $alreadyDone for anything that must not happen twice: it is asked before every new attempt.
function Invoke-Retry([scriptblock] $action, [scriptblock] $alreadyDone) {
    for ($try = 1; ; $try++) {
        try { return (& $action) }
        catch {
            if ($try -ge 6 -or "$_" -notmatch '\(5\d\d\)') { throw }
            Write-Host "    $_ Trying again."
            Start-Sleep -Seconds 5
            if ($alreadyDone -and (& $alreadyDone)) { return }
        }
    }
}

function Test-NexusVersion { [bool] @((Invoke-Nexus GET "/mod-files/$nexusFileId/versions").versions | Where-Object { $_.version.TrimStart('v') -eq $version }) }
function Test-NexusChangelog { [bool] @(Invoke-Nexus GET "/mods/$nexusModId/changelogs" | Where-Object { $_.version -eq $version }) }

function Invoke-Nexus([string] $method, [string] $path, $body) {
    $request = @{
        Method  = $method
        Uri     = "https://api.nexusmods.com/v3$path"
        Headers = @{ apikey = $script:nexusKey }
    }
    if ($null -ne $body) {
        $request.ContentType = 'application/json'
        $request.Body = [Text.Encoding]::UTF8.GetBytes((ConvertTo-Json $body -Depth 5))
    }
    # A repeated POST could add something twice, so whoever sends one decides about retrying it.
    $response = if ($method -eq 'POST') { Invoke-Web $request "Nexus $method $path" }
    else { Invoke-Retry { Invoke-Web $request "Nexus $method $path" } }
    # Read as UTF-8 by hand, Windows PowerShell guesses wrong.
    $text = [Text.Encoding]::UTF8.GetString($response.RawContentStream.ToArray())
    if ($text) { (ConvertFrom-Json $text).data }
}

function Send-NexusFile([string] $path) {
    $bytes = [IO.File]::ReadAllBytes($path)
    $upload = Invoke-Retry { Invoke-Nexus POST '/uploads/multipart' @{ filename = (Split-Path -Leaf $path); size_bytes = "$($bytes.Length)" } }

    # These addresses are already signed; the API key is not sent to them.
    $partSize = [int] $upload.part_size_bytes
    $parts = ''
    $number = 0
    foreach ($url in $upload.part_presigned_urls) {
        $offset = $number * $partSize
        $number++
        $part = New-Object byte[] ([math]::Min($partSize, $bytes.Length - $offset))
        [Array]::Copy($bytes, $offset, $part, 0, $part.Length)
        $response = Invoke-Web @{ Method = 'PUT'; Uri = $url; Body = $part; ContentType = 'application/octet-stream' } "Uploading part $number"
        $etag = "$($response.Headers['ETag'])".Trim('"')
        if (-not $etag) { throw "Uploading part ${number}: no ETag in the answer." }
        $parts += "<Part><PartNumber>$number</PartNumber><ETag>$etag</ETag></Part>"
    }
    $xml = [Text.Encoding]::UTF8.GetBytes("<CompleteMultipartUpload>$parts</CompleteMultipartUpload>")
    Invoke-Web @{ Method = 'POST'; Uri = $upload.complete_presigned_url; Body = $xml; ContentType = 'application/xml' } 'Completing the upload' | Out-Null

    Invoke-Retry { Invoke-Nexus POST "/uploads/$($upload.id)/finalise" } | Out-Null
    $deadline = (Get-Date).AddMinutes(10)
    while ((Invoke-Nexus GET "/uploads/$($upload.id)").state -ne 'available') {
        if ((Get-Date) -gt $deadline) { throw 'Nexus did not finish processing the upload within 10 minutes.' }
        Start-Sleep -Seconds 3
    }
    $upload.id
}

if ($Target -contains 'Nexus') {
    Write-Step 'Nexus Mods'
    $script:nexusKey = Get-NexusKey
    $versions = @((Invoke-Nexus GET "/mod-files/$nexusFileId/versions").versions)
    if ($versions.Count -eq 0) { throw "Nexus file $nexusFileId has no versions, is the id right?" }
    if (Test-NexusVersion) {
        Write-Host "    $version is already there, not uploading the file again"
    }
    elseif (-not $Publish) {
        Write-Host "    would upload the zip as `"$moduleId (Bannerlord $gameVersion)`", after $($versions[0].version)"
    }
    else {
        $uploadId = Send-NexusFile $zip
        # The previous version stays downloadable for people on that game version.
        $newVersion = @{
            upload_id                    = $uploadId
            name                         = "$moduleId (Bannerlord $gameVersion)"
            description                  = "Update for Bannerlord $gameVersion."
            version                      = $version
            file_category                = 'main'
            primary_mod_manager_download = $true
            allow_mod_manager_download   = $true
            show_requirements_pop_up     = $true
            update_mod_version           = $true
            archive_existing_file        = $false
        }
        Invoke-Retry { Invoke-Nexus POST "/mod-files/$nexusFileId/versions" $newVersion } { Test-NexusVersion } | Out-Null
        Write-Host '    file uploaded'
    }

    # Nexus adds to a version's changelog instead of replacing it, so send it only once.
    if (-not (Test-NexusChangelog)) {
        if ($Publish) {
            $newChangelog = @{ version = $version; changelog = ($noteLines -join "`n") }
            Invoke-Retry { Invoke-Nexus POST "/mods/$nexusModId/changelogs" $newChangelog } { Test-NexusChangelog } | Out-Null
            Write-Host '    changelog added'
        }
        else { Write-Host "    would add $($noteLines.Count) changelog lines" }
    }

    if ($Publish) {
        $live = (Invoke-Nexus GET "/mods/$nexusModId").description
        Write-Utf8 (Join-Path $repo 'modpage\nexus-description-before.bbcode') $live
        Invoke-Nexus PATCH "/mods/$nexusModId" @{ description = (Read-Utf8 $nexusText) } | Out-Null
        Write-Host '    description updated (the old one is in modpage\nexus-description-before.bbcode)'
    }
    else { Write-Host '    would update the description' }

    (Invoke-Nexus GET "/mod-files/$nexusFileId/versions").versions |
        ForEach-Object { Write-Host "    $($_.version)  $($_.name)  [$($_.category)]" }
    Write-Host '    https://www.nexusmods.com/mountandblade2bannerlord/mods/8308'
}

# --- Steam Workshop -----------------------------------------------------------

if ($Target -contains 'Steam') {
    Write-Step 'Steam Workshop'
    $steamId = 0
    if (Test-Path -LiteralPath $steamIdFile) { $steamId = [uint64] (Read-Utf8 $steamIdFile).Trim() }
    if ($CreateSteamItem -and $steamId) { throw "There already is a Workshop item: $steamId" }
    if (-not $CreateSteamItem -and -not $steamId) { Assert-Ready $false 'There is no Workshop item yet. Add -CreateSteamItem to make it.' }

    $noteFile = Join-Path $stage 'steam-notes.txt'
    Write-Utf8 $noteFile ("$version for Bannerlord $gameVersion`n[list]`n" + (($noteLines | ForEach-Object { "[*]$_" }) -join "`n") + "`n[/list]")

    $item = @{
        ContentFolder   = $module
        DescriptionFile = $steamText
        Tags            = @('Utility', 'Native', 'Singleplayer', "v$gameVersion")
        ChangeNoteFile  = $noteFile
        RequiredItems   = @($harmonySteamId)
    }
    if ($CreateSteamItem) { $item.Create = $true; $item.IdFile = $steamIdFile; $item.Title = 'Start as Anyone' }
    else { $item.ItemId = $steamId }
    if ($CreateSteamItem -or $Screenshots) {
        $item.PreviewImage = $previewImage
        $item.ScreenshotFolders = @($screenshotFolders | Where-Object { Test-Path -LiteralPath $_ })
    }

    if ($Publish) { & (Join-Path $PSScriptRoot 'steam-workshop.ps1') @item }
    else {
        $verb = if ($CreateSteamItem) { 'create a private item' } else { "update item $steamId" }
        Write-Host "    would $verb with the tags $($item.Tags -join ', ')"
    }
}

# --- GitHub -------------------------------------------------------------------

if ($Target -contains 'GitHub') {
    Write-Step 'GitHub'
    $existing = & gh release list --repo kerema14/StartAsAnyone --limit 100 --json tagName --jq '.[].tagName'
    if ($LASTEXITCODE -ne 0) { throw 'gh could not list the releases. Is it logged in?' }
    if ($existing -contains $tag) { Write-Host "    $tag is already there" }
    elseif (-not $Publish) { Write-Host "    would release $tag from $($commit.Substring(0, 7))" }
    else {
        $noteFile = Join-Path $stage 'github-notes.md'
        Write-Utf8 $noteFile $notes
        & gh release create $tag $zip --repo kerema14/StartAsAnyone --target $commit --title "Start as Anyone $version (Bannerlord $gameVersion)" --notes-file $noteFile
        if ($LASTEXITCODE -ne 0) { throw 'gh release create failed.' }
    }
}

Write-Step 'done'
