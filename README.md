# OpenLoco Object Editor
A modern implementation of 'LocoTool' for Locomotion `dat` file parsing and editing

# Screenshots

| **Object property editing** | **Graphics viewing and editing** |
|:-----:|:-----:|
| ![image](https://github.com/user-attachments/assets/1adb4be5-cc8e-46a0-9174-83e0634c2ad2) | ![image](https://github.com/user-attachments/assets/17bf5419-6e58-4903-9998-cda708be359a) |
| **String table editing** | **Light/dark mode** |
| ![image](https://github.com/user-attachments/assets/a60f6f62-084c-4bbd-ba66-0175177becef) | ![image](https://github.com/user-attachments/assets/3d0d36d2-17b9-4449-8940-f9820dcfdc5b) |
| **Advanced object search** | **Object repository browsing and downloading** |
| ![image](https://github.com/user-attachments/assets/68f9dbde-552b-4b56-9f0d-75d3df353bf8) | ![image](https://github.com/user-attachments/assets/98c37f5f-1325-4795-9729-2f1c8e1d4ce7) |
| **Scenario/Landscape/SaveGame data viewer** | **Palette swapping** |
| ![image](https://github.com/user-attachments/assets/6bffd1e1-fc74-4979-9b0f-ce3c23c74e0e) | ![image](https://github.com/user-attachments/assets/baef3750-91d8-46ef-bb64-e8d8cd8004b2) |



# How to use

## 1. Load an object folder
1. Click `Objects` -> `Add new folder`, which will open a folder browser window
2. Navigate to a folder that contains Locomotion object files
3. Click `Select Folder` to close the folder browser window
4. The editor will load all objects in that folder (recursively) and display them in the tree view on the left of the editor

## 2. Select an object to view/edit
1. Expand the tree-view of objects to one you wish to view or edit
2. Click on the object
3. It will appear in the editor view on the right side of the editor

## 3. Play
* Edit any of the properties and save the object to use in-game
* Export images from objects with graphics

## 4. Optional account sign-in
* Guest mode is the default and keeps all local editing and public cloud browsing/downloading available.
* Use the account button in the title bar (or `Settings` → `Account...`) to sign in with Discord (or the Development test provider) through your system browser.
* Signed-in users can edit and manage their own cloud objects and packs; Admins and Curators keep the same elevated permissions as the web service. Saving an edited cloud object uploads the new DAT (with its metadata) as a new cloud object version owned by your account; guest edits stay local in the downloads folder. Session tokens are stored encrypted with Windows DPAPI (or user-only file permissions on other platforms) in the editor's app-data folder, never in `settings.json`.
* Changing the Object Service server address in settings signs you out and clears the old session so tokens are never sent to a different server.

# Features

## 5.0.0+
- Object service now uses proper REST API
- Scenario viewer can download missing objects
- Rewritten DAT reading/writing to abstract DAT away from Objects
- All object properties are loaded and can be edited by the user
- Removed hex editor (not needed now that all objects are loaded correctly)
- MP3s can be loaded and converted into DAT files for game music
- Index files are now stored in settings folder
- Image naming and grouping
- Advanced object property searching

## 4.0.0+
- Backend support for object packs, scenario packs metadata
- DAT files exported with sawyer encoding
- Tabbed object viewer
- Indexing optimisations
- Basic image editing/viewing support (cropping, panning, zooming)
- Performance increases from virtualised folder tree
- Button shortcuts to copy objects to your game folders

## 3.0.0+
- Online mode
  - Can connect to the object repository to view and download any object stored in it
  - Automatic upload of 'undiscovered' dat files (ie dat files that don't exist in the object repository)
- Property/hex viewer has been ported over from 1.0.5/the WinForms editor (wasn't present in the 2.x releases)
- Vehicle animator
- G1.dat viewing/exporting/saving
- Editing of the inner list properties of vehicle objects (more to come soon)
- Indexed PNG image support
- Sprite animation
- Steam/GoG object variation support
- Savegame/Scenario/Landscape data viewer
- Palette hotswapping
- Music and sound effect file loading/saving as well as audio import and export

## 2.0.0+

- Cross-platform
- Dark mode
- Flag editing support
- Locomotion `ObjData` folder:
  - Can open and edit all object types
  - Can save object types back to `dat` file format (albeit with no encoding)
  - Can display image table and string table of all objects (and sound data for SoundObject), and allow editing of them
  - Can display image properties of images in the image table
  - Can handle many more objects than the 1.x.x version
  - Can change background colour of image viewer
  - Can play sound objects

## 1.0.5+

- Windows-only
- Property/hex viewer
- Locomotion `ObjData` folder:
  - Can open and edit all object types
  - Can save object types back to `dat` file format (albeit with no encoding)
  - Can display image table and string table of all objects (and sound data for SoundObject), and allow editing of them
- Locomotion `Data` folder:
  - Supported
    - `G1.dat` - the graphics file
      - display its graphics
      - export all images to folder
      - import all images from folder
    - `css1.dat` - the sound effects file
      - play each sound effect individually
      - export a sound effect to wav
      - import a sound effect from wav
      - write a new `css1.dat` file with your new sound effects
    - `css{2-5}.dat` - the 'system' music tracks
      - play each tracks
      - export a track to wav
      - import a track from wav
      - write a new `css{2-5}.dat` file with your new track
  - Unsupported
    - Tutorial files, eg `tut1024_1.dat`
    - Extra language files, eg `kanji.dat`
    - Map loading, eg `title.dat`, or any other save game

# Misc

## Settings
- The program settings file, `settings.json` will be created on first startup. It is located at:
  - Windows: `%APPDATA%\\Roaming\\OpenLoco Object Editor\\`
  - Linux/macOSX: `/~/<user>/.config/OpenLoco Object Editor`
- This file is used to store where the users' object folder paths are, and other program data
- Feel free to inspect it and change it if necessary, or even delete it if you mess things up too much - the editor will recreate a fresh one!

## Indexing
- When the editor first loads a directory containing objects it will scan every file to make an index and save that into an index folder in `objectIndices` folder in the settings folder (see above)
- This indexing is relatively slow, but only needs to run once/when the folder contents change
- On subsequent uses of the editor, the index file will be loaded instead, and this is fast
- The editor will print a log message if it detects changes in the folder and thinks you need to reindex it
- In Online mode, and if you have enabled automatic object discovery in the settings, the editor will check your DAT files against the online database and see if there are any new files

## Unit Testing
- All object types have a unit test which
  - Loads a pre-determined object file of that type
  - Asserts all (or most) of its values are correct
  - Saves the file to memory
  - Reloads the just-saved version of the file
  - Checks that the reloaded file is the same as the originally-loaded file, byte for byte. This is a byte comparison of the *decoded and decompressed* bytes, not the *on-disk* bytes
- Some tests read the original Locomotion game data from a local path (see `tests/Shared/TestConstants.cs`). These are tagged `RequiresGameData` and are excluded from CI with `dotnet test tests/Desktop.Tests/Desktop.Tests.csproj --filter "TestCategory!=RequiresGameData"` and `dotnet test tests/ObjectService.Tests/ObjectService.Tests.csproj --filter "TestCategory!=RequiresGameData"`; run the suites without the filter locally to include them.
- Frontend logic tests live in `tests/ObjectService.Web.Tests` and run with `dotnet test tests/ObjectService.Web.Tests/ObjectService.Web.Tests.csproj --filter "TestCategory!=RequiresGameData"` (they have no game-data dependent tests).

# Future Plans/Features
- [x] Better flag editing support
- [ ] Validation of object limits/sane values
- [x] Detection of bugged objects
- [ ] Support/edit tutorials
- [x] Support/edit maps/savegames/scenarios
- [ ] Support language files
- [x] Vehicle previewer
- [ ] Better G1 support including palette file editing
- [ ] Export/convert object to a future modern OpenLoco file format
- [x] Dark mode
- [x] Cross-platform support
- [x] Full unit-testing suite
- [ ] Blank template objects for object creation from scratch
- [x] Use a proper C# image library for image creation instead of WinForms
- [x] Export/import sounds

...many more things

# Building
- Open `ObjectEditor.slnx` in Visual Studio (or one of the focused solutions below)
  - `ObjectEditor.Desktop.slnx` contains the Avalonia Object Editor, its supporting projects and desktop tests
  - `ObjectEditor.ObjectService.slnx` contains the .NET Aspire AppHost, API, web frontend, shared client and service tests
  - You'll need the `Avalonia for Visual Studio` plugin to use the visual XAML previewer, but it isn't required to actually build or run the editor

## Repository layout
- `src/Core`: shared libraries used by both applications (`Common`, `Dat`, `Definitions`, `Index`, `Shared`)
- `src/Editor`: desktop applications and tools (`Desktop.Gui`, `Desktop.GuiUpdater`, `Cli.Console`, `Desktop.DatabaseTools`, `Cli.PaletteGenerator`)
- `src/Service`: the object service and its .NET Aspire projects (`ObjectService.AppHost`, `ObjectService.Api`, `ObjectService.Web`, `ObjectService.ServiceDefaults`, `ObjectService.Client`)
- `tests`: unit tests, split into `Desktop.Tests`, `ObjectService.Tests` and `ObjectService.Web.Tests`

## Running the Object Service
The object service is orchestrated with .NET Aspire. From the repository root:
- `dotnet run --project src/Service/ObjectService.AppHost` (or `aspire run`) starts the API (`objectservice-api`) and the Blazor frontend (`objectservice-web`) and opens the Aspire dashboard
- The Blazor frontend talks to the API through Aspire service discovery and keeps API tokens server-side behind an HttpOnly BFF session cookie
- See `src/Service/ObjectService.Api/README.md` for service configuration, user-secrets and frontend details

## Deploying the Object Service
The Object Service is deployed to the live Ubuntu server (`192.168.1.155`) with `aspire deploy` via the local agent skill [`.github/skills/deploy-object-service/SKILL.md`](.github/skills/deploy-object-service/SKILL.md). The skill builds Linux amd64 API/Web container archives locally, streams them over SSH (no registry required), runs Docker Compose on the server, reuses the existing host `cloudflared` tunnel, and cuts over from the legacy systemd-hosted executable with health checks and rollback.

Quick start from the repository root:

```powershell
# Read-only server discovery (needs an SSH user first)
.\.github\skills\deploy-object-service\scripts\discover.ps1 -SshUser <user>

# Copy the template and fill in server-specific values (gitignored)
Copy-Item .github\skills\deploy-object-service\deployment.example.json .deploy\objectservice.deployment.json

# Store required deployment secrets in the local Aspire Production secret store
.\.github\skills\deploy-object-service\scripts\set-secrets.ps1 -GenerateJwtKey

# Validate the pipeline, then deploy after approving cutover from the legacy service
.\.github\skills\deploy-object-service\scripts\deploy.ps1 -ListSteps
.\.github\skills\deploy-object-service\scripts\deploy.ps1 -ConfirmCutover
```

Server-specific configuration lives in `.deploy/objectservice.deployment.json` (gitignored) and the local Aspire Production secret store; never commit it. See the skill for the full parameter reference, cutover/data migration notes, cloudflared ingress requirements and rollback guidance.

# Deploying
Releases are built and published by the [`Release` workflow](.github/workflows/release.yml), which runs whenever a version tag is pushed.

1. Create and push the tag, e.g. `./tag.sh 5.14.0` (or `git tag -a 5.14.0 -m "tag 5.14.0" && git push origin refs/tags/5.14.0`).
   - Tags must be bare `MAJOR.MINOR.PATCH` versions (no `v` prefix, no prerelease suffix) because the in-app updater parses the tag name as a semantic version.
   - `tag.sh` refuses to run if the tag already exists locally or on the remote, because pushing an existing tag is a no-op and the release would silently never run.
2. The workflow runs the tests, builds the editor and updater for `win-x64`, `linux-x64`, `osx-arm64` and `osx-x64`, and creates a **draft** GitHub release with the archives attached:
   - Windows: `object-editor-<version>-win-x64.zip`
   - Linux: `object-editor-<version>-linux-x64.tar`
   - macOS (Apple Silicon): `object-editor-<version>-osx-arm64.zip` containing `ObjectEditor.app`
   - macOS (Intel): `object-editor-<version>-osx-x64.zip` containing `ObjectEditor.app`
3. Fill in the release notes on GitHub and publish the draft.

If a release fails part-way through, re-run the workflow from the Actions tab (`Run workflow`, selecting the version tag as the ref) rather than deleting and re-pushing the tag. The workflow refuses to overwrite a release that has already been published, but will happily replace a leftover draft.

The workflow requires the `SIXLABORS_LICENSE_KEY` and `AVALONIA_LICENSE_KEY` repository secrets (Settings > Secrets and variables > Actions); the build fails with a clear error if either is missing.

`build.sh` is still available for producing the same archives locally, e.g. `./build.sh 5.14.0` (outputs go to `artifacts/`). On macOS it uses the same [`scripts/package-macos.sh`](scripts/package-macos.sh) script as CI, so local bundles match the release bundles.

## macOS app bundle
The macOS release artifacts are proper `ObjectEditor.app` bundles assembled by [`scripts/package-macos.sh`](scripts/package-macos.sh):

```
ObjectEditor.app/
  Contents/
    Info.plist              bundle id com.openloco.objecteditor, version from the release tag,
                            LSMinimumSystemVersion 15.0 (.NET 10 minimum), category, hi-DPI
    PkgInfo                 APPL????
    MacOS/
      ObjectEditor          self-contained .NET editor executable + native libraries
      ObjectEditorUpdater   self-contained in-app updater
      ...                   remaining self-contained runtime files
    Resources/
      loco_icon.icns        multi-resolution Apple icon
```

The packaging script validates the Info.plist (`plutil -lint`), the `.icns` header, the executable architecture (`lipo`/`file` and Mach-O magic), signs the bundle with `codesign`, verifies it with `codesign --verify --deep --strict`, and checks the resulting archive contains the expected bundle layout.

By default the bundle is **ad-hoc signed** (`codesign --sign -`), which is sufficient for locally built bundles but is not notarized; users who download the release zip may need to right-click `ObjectEditor.app` and choose **Open** (or clear the quarantine attribute with `xattr -dr com.apple.quarantine ObjectEditor.app`). To produce a Developer ID signed and notarized release, configure these optional repository secrets:

- `MACOS_CERTIFICATE_P12` – base64-encoded Developer ID Application `.p12` certificate
- `MACOS_CERTIFICATE_PASSWORD` – password for the `.p12`
- `MACOS_SIGN_IDENTITY` – signing identity name shown by `security find-identity -v -p codesigning`
- `MACOS_NOTARY_APPLE_ID`, `MACOS_NOTARY_TEAM_ID`, `MACOS_NOTARY_PASSWORD` – Apple notarization credentials

If import/signing/notarization secrets are not configured, the build still succeeds with an ad-hoc signed bundle. The in-app updater downloads the arch-matching `osx-<arch>.zip`, extracts the new `ObjectEditor.app` bundle beside the installed one, swaps it in safely, restores executable permissions and relaunches the bundle through `open`.

# Database Schema Migration
- `dotnet ef migrations add <MigrationName>`
- `dotnet ef database update`

# Disclaimer and Terms of Service
When you run the editor and select a folder to browse, you give permission for the editor to read all DAT objects in that folder (and no other type of object or file). By doing this, you hereby give permission for the editor to check the DAT files in that directory against the master list in the object service. If a file is discovered that is not listed in the service, the editor will automatically upload the file to the service for archiving. These are the terms for using the object editor and object service. If you disagree with these terms, do not use the editor or service.
