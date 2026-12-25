<#
.SYNOPSIS
    Creates or updates the mod's Steam Workshop item through the running Steam client.

.DESCRIPTION
    There is no login here: Steam has to be running and logged in, and the upload happens as
    that account. It uses the Steamworks.NET.dll that ships with the game.

    The game has its own uploader (TaleWorlds.MountAndBlade.SteamWorkshop.exe), but it exits
    with 0 even when the upload failed, waits for a key press and resets the title to the module
    name on every update.

    tools/release.ps1 calls this. Run it by hand only to look at the item:
    powershell -File tools/steam-workshop.ps1 -ItemId 123
#>
[CmdletBinding()]
param(
    # The Workshop item. 0 with -Create makes a new one.
    [uint64] $ItemId = 0,

    # Make a new item. It starts out private.
    [switch] $Create,

    # The new item's id is written here as soon as Steam hands it out, so that a failure later
    # in the run cannot leave an item nobody knows about.
    [string] $IdFile,

    # Anything left out below stays as it is on Steam.
    [string] $ContentFolder,
    [string] $Title,
    [string] $DescriptionFile,
    [string] $PreviewImage,
    [string[]] $ScreenshotFolders,
    [string[]] $Tags,
    [string] $ChangeNoteFile,
    [uint64[]] $RequiredItems,

    # Let everyone see the item. Nothing else changes who can see it.
    [switch] $MakePublic
)

$ErrorActionPreference = 'Stop'

$game = $env:BANNERLORD_GAME_DIR
if (-not $game) { throw 'BANNERLORD_GAME_DIR is not set.' }
$binDir = Join-Path $game 'bin\Win64_Shipping_Client'
$steamworks = Join-Path $binDir 'Steamworks.NET.dll'
if (-not (Test-Path -LiteralPath $steamworks)) { throw "Steamworks.NET.dll not found under $binDir" }
if (-not [Environment]::Is64BitProcess) { throw 'Run this from 64-bit PowerShell.' }

[Reflection.Assembly]::LoadFrom($steamworks) | Out-Null
Add-Type -ReferencedAssemblies $steamworks -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Steamworks;

public static class SaaWorkshop
{
    const uint Bannerlord = 261550;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SetDllDirectory(string path);

    public static bool NeedsAgreement;

    public static void Open(string binDir)
    {
        // Where steam_api64.dll is, and which game this is about. The variable does the job of
        // a steam_appid.txt.
        SetDllDirectory(binDir);
        Environment.SetEnvironmentVariable("SteamAppId", Bannerlord.ToString());
        if (!SteamAPI.Init()) throw new Exception("Could not connect to Steam. Is it running and logged in?");
        if (!SteamUser.BLoggedOn()) throw new Exception("Steam is running but not logged in (or offline).");
    }

    public static void Close() { SteamAPI.Shutdown(); }

    public static string Account() { return SteamFriends.GetPersonaName(); }

    static T Wait<T>(SteamAPICall_t call, string what, int seconds, Action tick) where T : struct
    {
        T result = default(T);
        bool done = false, failed = false;
        CallResult<T> callResult = CallResult<T>.Create(delegate(T r, bool ioFailure)
        {
            result = r;
            failed = ioFailure;
            done = true;
        });
        callResult.Set(call);
        Stopwatch clock = Stopwatch.StartNew();
        while (!done)
        {
            if (clock.Elapsed.TotalSeconds > seconds) throw new Exception(what + ": no answer from Steam after " + seconds + "s.");
            SteamAPI.RunCallbacks();
            if (tick != null) tick();
            Thread.Sleep(100);
        }
        if (failed) throw new Exception(what + ": Steam reported a connection failure.");
        return result;
    }

    static void Check(EResult result, string what)
    {
        if (result != EResult.k_EResultOK) throw new Exception(what + " failed: " + result);
    }

    static void Check(bool ok, string what)
    {
        if (!ok) throw new Exception("Steam did not accept the " + what + ".");
    }

    public static ulong Create()
    {
        CreateItemResult_t r = Wait<CreateItemResult_t>(
            SteamUGC.CreateItem(new AppId_t(Bannerlord), EWorkshopFileType.k_EWorkshopFileTypeCommunity),
            "Creating the item", 60, null);
        Check(r.m_eResult, "Creating the item");
        NeedsAgreement |= r.m_bUserNeedsToAcceptWorkshopLegalAgreement;
        return r.m_nPublishedFileId.m_PublishedFileId;
    }

    public static void Update(ulong id, bool makePrivate, string title, string description, string content,
        string preview, string[] tags, string[] screenshots, string note)
    {
        uint oldScreenshots = screenshots == null ? 0 : ScreenshotCount(id);

        UGCUpdateHandle_t update = SteamUGC.StartItemUpdate(new AppId_t(Bannerlord), new PublishedFileId_t(id));
        if (makePrivate)
            Check(SteamUGC.SetItemVisibility(update, ERemoteStoragePublishedFileVisibility.k_ERemoteStoragePublishedFileVisibilityPrivate), "visibility");
        if (!string.IsNullOrEmpty(title)) Check(SteamUGC.SetItemTitle(update, title), "title");
        if (!string.IsNullOrEmpty(description)) Check(SteamUGC.SetItemDescription(update, description), "description");
        if (!string.IsNullOrEmpty(content)) Check(SteamUGC.SetItemContent(update, content), "mod folder");
        if (!string.IsNullOrEmpty(preview)) Check(SteamUGC.SetItemPreview(update, preview), "preview image");
        if (tags != null && tags.Length > 0) Check(SteamUGC.SetItemTags(update, new List<string>(tags)), "tags");
        if (screenshots != null)
        {
            // Backwards, because removing one moves the ones after it.
            for (uint i = oldScreenshots; i > 0; i--) Check(SteamUGC.RemoveItemPreview(update, i - 1), "removal of an old screenshot");
            foreach (string file in screenshots)
                Check(SteamUGC.AddItemPreviewFile(update, file, EItemPreviewType.k_EItemPreviewType_Image), "screenshot " + file);
        }

        EItemUpdateStatus last = EItemUpdateStatus.k_EItemUpdateStatusInvalid;
        SubmitItemUpdateResult_t r = Wait<SubmitItemUpdateResult_t>(
            SteamUGC.SubmitItemUpdate(update, note ?? string.Empty), "Uploading", 900, delegate
            {
                ulong sent, total;
                EItemUpdateStatus now = SteamUGC.GetItemUpdateProgress(update, out sent, out total);
                if (now != last && now != EItemUpdateStatus.k_EItemUpdateStatusInvalid)
                    Console.WriteLine("    " + now.ToString().Replace("k_EItemUpdateStatus", ""));
                last = now;
            });
        Check(r.m_eResult, "Uploading");
        NeedsAgreement |= r.m_bUserNeedsToAcceptWorkshopLegalAgreement;
    }

    public static void MakePublic(ulong id)
    {
        UGCUpdateHandle_t update = SteamUGC.StartItemUpdate(new AppId_t(Bannerlord), new PublishedFileId_t(id));
        Check(SteamUGC.SetItemVisibility(update, ERemoteStoragePublishedFileVisibility.k_ERemoteStoragePublishedFileVisibilityPublic), "visibility");
        SubmitItemUpdateResult_t r = Wait<SubmitItemUpdateResult_t>(SteamUGC.SubmitItemUpdate(update, string.Empty), "Making the item public", 120, null);
        Check(r.m_eResult, "Making the item public");
        NeedsAgreement |= r.m_bUserNeedsToAcceptWorkshopLegalAgreement;
    }

    public static void Require(ulong id, ulong requiredId)
    {
        AddUGCDependencyResult_t r = Wait<AddUGCDependencyResult_t>(
            SteamUGC.AddDependency(new PublishedFileId_t(id), new PublishedFileId_t(requiredId)),
            "Adding a required item", 60, null);
        // Steam answers "duplicate" when it is already on the list.
        if (r.m_eResult != EResult.k_EResultDuplicateRequest) Check(r.m_eResult, "Adding a required item");
    }

    static UGCQueryHandle_t Query(ulong id, out SteamUGCDetails_t details)
    {
        PublishedFileId_t[] ids = new PublishedFileId_t[] { new PublishedFileId_t(id) };
        UGCQueryHandle_t query = SteamUGC.CreateQueryUGCDetailsRequest(ids, 1);
        SteamUGC.SetReturnChildren(query, true);
        SteamUGC.SetReturnAdditionalPreviews(query, true);
        SteamUGC.SetReturnLongDescription(query, true);
        SteamUGCQueryCompleted_t r = Wait<SteamUGCQueryCompleted_t>(SteamUGC.SendQueryUGCRequest(query), "Reading the item", 60, null);
        Check(r.m_eResult, "Reading the item");
        Check(SteamUGC.GetQueryUGCResult(query, 0, out details), "item lookup");
        Check(details.m_eResult, "Reading item " + id);
        return query;
    }

    static uint ScreenshotCount(ulong id)
    {
        SteamUGCDetails_t details;
        UGCQueryHandle_t query = Query(id, out details);
        uint count = SteamUGC.GetQueryUGCNumAdditionalPreviews(query, 0);
        SteamUGC.ReleaseQueryUGCRequest(query);
        return count;
    }

    public static void Describe(ulong id)
    {
        SteamUGCDetails_t d;
        UGCQueryHandle_t query = Query(id, out d);
        PublishedFileId_t[] children = new PublishedFileId_t[d.m_unNumChildren];
        if (children.Length > 0) SteamUGC.GetQueryUGCChildren(query, 0, children, (uint)children.Length);
        uint screenshots = SteamUGC.GetQueryUGCNumAdditionalPreviews(query, 0);
        SteamUGC.ReleaseQueryUGCRequest(query);

        Console.WriteLine("    title:        " + d.m_rgchTitle);
        Console.WriteLine("    visibility:   " + d.m_eVisibility.ToString().Replace("k_ERemoteStoragePublishedFileVisibility", ""));
        Console.WriteLine("    tags:         " + d.m_rgchTags);
        Console.WriteLine("    size:         " + d.m_nFileSize + " bytes");
        Console.WriteLine("    preview:      " + d.m_nPreviewFileSize + " bytes, " + screenshots + " screenshot(s)");
        Console.WriteLine("    description:  " + d.m_rgchDescription.Length + " characters");
        Console.WriteLine("    needs items:  " + string.Join(", ", Array.ConvertAll(children, c => c.m_PublishedFileId.ToString())));
        Console.WriteLine("    updated:      " + new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(d.m_rtimeUpdated).ToLocalTime());
    }
}
'@

function Read-Utf8([string] $path) { [IO.File]::ReadAllText((Resolve-Path -LiteralPath $path).ProviderPath).Replace("`r`n", "`n") }
function Get-FullPath([string] $path) { (Resolve-Path -LiteralPath $path).ProviderPath }

# Everything is read and checked before Steam is contacted.
$description = $null; $note = $null; $content = $null; $preview = $null; $screenshots = $null
if ($DescriptionFile) {
    $description = Read-Utf8 $DescriptionFile
    $size = [Text.Encoding]::UTF8.GetByteCount($description)
    if ($size -ge 8000) { throw "The Steam description is $size bytes, the limit is 7999." }
}
if ($ChangeNoteFile) { $note = Read-Utf8 $ChangeNoteFile }
if ($ContentFolder) {
    $content = Get-FullPath $ContentFolder
    if (-not (Test-Path -LiteralPath (Join-Path $content 'SubModule.xml'))) { throw "No SubModule.xml in $content" }
}
if ($PreviewImage) {
    $preview = Get-FullPath $PreviewImage
    if ((Get-Item -LiteralPath $preview).Length -ge 1MB) { throw "The preview image has to be under 1 MB: $preview" }
}
if ($ScreenshotFolders) {
    $files = @($ScreenshotFolders | ForEach-Object { Get-ChildItem -LiteralPath $_ -Filter '*.jpg' -File | Sort-Object Name })
    if ($files.Count -eq 0) { throw "No .jpg screenshots in $($ScreenshotFolders -join ', ')" }
    foreach ($file in $files) { if ($file.Length -ge 1MB) { throw "Steam wants screenshots under 1 MB: $($file.FullName)" } }
    $screenshots = [string[]] @($files | ForEach-Object { $_.FullName })
}
if ($Create -and $ItemId) { throw 'Give either -Create or -ItemId.' }
if (-not $Create -and -not $ItemId) { throw 'Give -ItemId, or -Create for a new item.' }

$changes = $Create -or $content -or $Title -or $description -or $preview -or $screenshots -or $Tags

[SaaWorkshop]::Open($binDir)
try {
    Write-Host "    Steam account: $([SaaWorkshop]::Account())"
    if ($Create) {
        $ItemId = [SaaWorkshop]::Create()
        if ($IdFile) { [IO.File]::WriteAllText($IdFile, "$ItemId") }
        Write-Host "    created item $ItemId"
    }
    if ($changes) {
        [SaaWorkshop]::Update($ItemId, [bool] $Create, $Title, $description, $content, $preview, $Tags, $screenshots, $note)
    }
    foreach ($required in $RequiredItems) { [SaaWorkshop]::Require($ItemId, $required) }
    if ($MakePublic) { [SaaWorkshop]::MakePublic($ItemId) }

    [SaaWorkshop]::Describe($ItemId)
    Write-Host "    https://steamcommunity.com/sharedfiles/filedetails/?id=$ItemId"
    if ([SaaWorkshop]::NeedsAgreement) {
        Write-Warning 'Nobody can see the item until you accept the Workshop agreement: https://steamcommunity.com/sharedfiles/workshoplegalagreement'
    }
}
finally {
    [SaaWorkshop]::Close()
}
