# After School

After School is a Windows visual novel library and launcher with VNDB search, custom entries, playtime tracking, and optional Japanese locale support.

**[Download AfterSchool.exe for Windows x64](https://github.com/HWeebGamer/AfterSchool/releases/latest/download/AfterSchool.exe)**

![After School start screen](docs/start.png)

## Updating

**Already on v1.0.0?** Close After School and download [AfterSchoolUpdater.exe](https://github.com/HWeebGamer/AfterSchool/releases/latest/download/AfterSchoolUpdater.exe). Put it beside AfterSchool.exe or select your existing copy when prompted. Run it and confirm the version and destination. The updater needs Windows .NET Framework 4.8 and a writable app folder.

**On v1.0.1 or later**, open **Settings → Save and check for updates**. Finish any running games first. The updater checks the latest stable GitHub release and asks before installing a newer version. It checks the download against GitHub's SHA-256 digest, keeps the previous EXE as a versioned .bak file and restarts the app. Library data, art, settings and playtime stay in place. To restore the previous build, close the app and rename the backup to AfterSchool.exe after moving the newer EXE aside.

Starting with the v1.0.2 updater, successful updates retain up to two previous app executables. Only published releases appear in the updater. Main branch commits do not trigger an update.

## Getting started

Download and run AfterSchool.exe. The executable includes the .NET runtime. It is unsigned.

1. Select **Add your first game** and browse to a game directory. If there is exactly one EXE in that directory, the app selects it. Check the selection before launching. Use **Choose** for a launcher in a subfolder.
2. Set the title and reading category. Select **Search VNDB** and check the selected match. The search sends your title to VNDB. Local paths stay on the computer.
3. Select **Add to library** to import details. Use **Skip lookup** to save offline. Search again under **Edit** to refresh an entry. Editing the display name alone keeps the existing link.
4. Use **Play** to launch a trusted executable, the heart for favorites, and **Edit** to change reading status or remove an entry. Removal leaves the game files in place.

The [VNDB Kana API](https://api.vndb.org/kana) provides title-level metadata and artwork. Different editions may share one entry. Cover thumbnails serve as library icons. Previews open in a larger viewer. Cast entries with spoiler flags are excluded and tagged spoilers are hidden. Images require at least one rating and zero reported sexual and violence scores. Community ratings can be incomplete. A flower stands in for missing artwork.

Library data and cached images are in `%LOCALAPPDATA%\AfterSchool`. Back up library.json with the app closed. The previous save is library.json.bak. Internet access is needed for lookups and uncached images. Run one copy of the app at a time.

## Artwork and startup

The launcher draws visible rows first, then gradually loads the first 48 covers and the selected game's preview and character thumbnails. Other images load as you browse. Opening a full preview reuses the original when available. The launcher shares simultaneous requests and keeps up to 64 MiB of decoded game images in memory, in addition to images currently displayed.

Resized images are stored in `%LOCALAPPDATA%\AfterSchool\Thumbnails` with a 128 MiB cleanup target. You can delete that folder with the launcher closed. It rebuilds from CustomArt and the VNDB originals in Art. The thumbnail limit does not include those originals. The Windows build trades a larger EXE for less startup decompression.

## Automatic backups

After School creates local restore points for the library, playtime, favourites, character profiles, settings, custom artwork and active background. This is on by default. It runs at startup with existing data, after library or settings changes, when games finish and about every 30 minutes during play. Ordinary 30-second playtime saves still go to the live library.

Open **Settings → Manage backups** for the history, storage used, **Back up now** and **Restore selected**. Finish playing before restoring. Restoring replaces the saved library and settings, including playtime. If the library is missing or unreadable, startup offers to recover a usable backup. The separate library.json.bak remains a fallback.

After School keeps up to 10 library versions, preferring recent changes and snapshots from distinct days. Identical images share storage. The target is 512 MiB, with the latest complete snapshot always retained even if it exceeds the target. The backup folder is **%LOCALAPPDATA%\AfterSchool\Backups**. Copy the whole folder including Media to a different drive to protect against disk failure. Keep backups private because they include local paths. Downloadable VNDB image cache files, game installations and Locale Emulator binaries are excluded.

### Optional game saves

Under **Add game** or **Edit**, check the detected folder and choose **Back up once** or enable **Automatically back up game saves**. The app checks the first matching folder under the game directory in this order — save, saves, savedata, save_data, save data, save-data, game\saves. Locations outside the game directory, including Documents and AppData, are not scanned. Linked files, linked folders and common executable or script files are skipped. Only enable this for a folder containing the intended game saves.

Automatic copies run when you save the entry, at startup, after play and when closing during play. Each game directory has its own ZIP history under Backups\GameSaves. Up to three distinct versions are kept per directory with a separate 256 MiB target. Folders over 256 MiB or 10,000 files are skipped with a warning. **Recover a copy** verifies the selected archive and extracts into a fresh folder. Close the game and check the files before copying them back. Library restores do not change live game saves. Keep the same game directory in the editor to access its history.

## Japanese locale

Under **Add game** or **Edit**, select the game executable, tick **Launch in Japanese locale**, save and press **Play**. The option is off by default. Each title remembers its own setting, including custom entries. Leave the box clear for a normal launch.

After School automatically detects your registered [Locale Emulator](https://github.com/xupefei/Locale-Emulator) installation. In **Settings → Locale Emulator**, you can also choose LEProc.exe manually. The manager reads LEConfig.xml and selects the non-admin **Run in Japanese** profile, or another non-admin ja-JP profile when that name is unavailable. It leaves your Windows settings and profile files unchanged.

For a private copy, open **Settings → Locale Emulator → Install from GitHub** and then **Save settings**. After School downloads [version 2.5.0.1](https://github.com/xupefei/Locale-Emulator/releases/tag/v2.5.0.1), checks the archive against a pinned SHA-256 digest, and creates a Japanese profile under `%LOCALAPPDATA%\AfterSchool\LocaleEmulator\2.5.0.1`. This leaves your registered copy and Explorer menus unchanged. **Use local copy** selects the downloaded copy again. **Auto-detect** switches back to your registered installation. **Releases** opens the project's GitHub release history.

Use the native 32-bit game executable. Locale Emulator cannot launch 64-bit games in Japanese locale. Managed .NET programs may retain the system language and code page. This option does not translate text.

For playtime, the manager looks for a new process with the exact selected game path for up to 12 seconds. Separate launchers that start a different EXE can interrupt tracking.

## Developer filters and custom entries

Use **All developers** to filter by developer, or select **Unassigned** to find missing data. Search checks both titles and developer names. **Developer A–Z** and **Developer Z–A** keep favourites first and place missing developers last within each group. VNDB imports use developer credits. Co-developed titles appear under each developer.

In **Add game** or **Edit**, select **Custom** to set your own developer, release date, synopsis, cover, screenshots and character profiles. Separate multiple developer names with semicolons. Release dates accept YYYY, YYYY-MM or YYYY-MM-DD. The folder and title are required. Other fields are optional. Scroll down to manage images and characters.

Custom artwork is copied to the CustomArt folder under the library data directory. Include it in backups. Removing an entry leaves those files intact. Switching an imported game to Custom preserves existing details unless you change them. A later VNDB import can replace custom metadata after confirmation.

## Settings and playtime

Open **Settings** on the start screen or at the bottom of the library. Choose Day or Night, preview a PNG, JPEG or BMP, and select **Save settings**. A copy of your image stays locally in the app data folder as background.img. Use **Use theme background** to switch back to the campus. The saved copy can remain on disk until replaced. Falling petals can be disabled independently.

Favourites appear first in every sort, including **Most played**. Filters and search still limit the visible games.

Playtime starts with **Play** and measures how long the selected executable runs, including idle time. Select the actual game executable when possible. A separate launcher may close before the game does. Keep the manager open or minimised. It saves every 30 seconds, when a game exits and when you confirm closing during play. Older entries start at zero because previous versions did not record durations.

## Build and test

Use the .NET 10 SDK on Windows x64 with .NET Framework 4.8. The build uses the Windows Framework C# compiler to create the standalone updater and embed it in the app. Both EXEs are written to dist.

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=false -p:NuGetAudit=false -p:DebugType=None -o dist
.\dist\AfterSchool.exe --check --live | Out-Null
Get-Content check.log
```

Omit --live for a fixture-only test. Tests use a separate temporary library, render PNGs in the current working directory, and use a short-lived copy of the app for timing without starting a game.
