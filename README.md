# NullGlyph

NullGlyph is a compact Windows picker for icons, logos, and emoji. It opens at the bottom-right of the primary display. Close and Minimize hide it in the Windows notification area. Click the tray icon or relaunch the pinned EXE to restore the existing window. Right-click the tray icon and choose Exit NullGlyph to quit.

Open `NullGlyph.slnx` in Visual Studio 2026 with the **.NET desktop development** workload. Build and run with F5. The compact release uses the .NET 10 Desktop Runtime and Microsoft Edge WebView2 Runtime.

- `MainWindow.xaml` and `MainWindow.xaml.cs` contain the Windows shell and clipboard, file, and tray integration.
- `app/index.html`, `app/style.css`, and `app/main.js` contain the picker and local search.
- `app/packs` holds the compressed Iconify snapshots for Lucide, Tabler, Phosphor, Simple Icons, OpenMoji, and Twemoji. `app/licenses` contains their upstream terms. Simple Icons brand marks may have separate terms.

Use the palette button to pick a theme. Neon Purple is the default, and the last selection is remembered. Use **Ctrl+K** to focus search. Select a glyph to copy SVG or its Unicode emoji, save it to favorites, or export SVG/PNG with embedded license credits. Choose a preset or custom longest edge up to 2048 px and paste the full path to an existing project folder, or leave the destination blank to use **Documents → NullGlyph Exports**. SVG remains vector artwork and the asset keeps its aspect ratio. Descriptive search uses local synonyms and ranking.

**All** shows general-use SVG icons and logos plus standard Unicode text emoji. **Development** shows SVG icons and logos. **Discord** exposes separate text emoji, sticker images, GIFs and the Blob Emoji pack. Messenger and WhatsApp show Unicode text emoji for their own clients to render. No platform-specific artwork appears in the general or development search results.

Right-click a result to copy the format appropriate to the active context and show the copy notification. **Auto-paste** is optional and starts off. When it is on, right-click an SVG or text emoji, click a destination window once, then click inside an editable field in that window. The app sends one paste shortcut only while the clipboard is unchanged and within 20 seconds. It checks the clicked field through Windows accessibility. PNGs, GIFs, inaccessible fields, and password fields use ordinary manual paste. **Saved** filters the current context and asset type. Change context without retyping the query. Use **View** on emoji and Discord artwork to switch between **All**, **Alphabetical A–Z**, and **Categories**. The Unicode 17.0 qualification and category data is from the Unicode Consortium. Its license is in the app/licenses folder.

**Discord → Sticker images** includes Microsoft's MIT-licensed Fluent Emoji and Google's Animated Noto Emoji, licensed under CC BY 4.0. The bundled Noto GIFs were resized to fit within 160 pixels. The official Blob Emoji community artwork is licensed under Apache 2.0. It includes static WebP stickers and GIFs converted and resized from the published animated WebP files. **Copy GIF** copies the animated file to the Windows clipboard for pasting as an attachment. For Noto GIFs, **Copy link** copies the original Google-hosted GIF URL. **Save GIF** exports the bundled file and credits, and **Copy credit** copies the attribution.

Publish from the solution folder with the .NET SDK. Send the output to a folder outside the source.

```powershell
dotnet publish NullGlyph.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:CopyDocumentationFilesFromPackages=false -o ../NullGlyph-release
```

## Windows installer

Run `installer\Build-Installer.cmd` from the solution folder to create `Releases\NullGlyph-Setup-<version>.exe` for 64-bit Windows. Setup shows each selected pack as it copies files. It includes the .NET desktop runtime and uses the installed Microsoft Edge WebView2 Runtime.

All packs are recommended and selected for a fresh install. The shared Unicode emoji pack works in WhatsApp, Messenger, and other applications. The Discord pack adds text emoji, stickers, GIFs, and Blob Emoji. Setup also lets you choose the installation directory and the default folder for exported glyphs. Uninstalling keeps your exports.

For a new release, bump `Version` in `NullGlyph.csproj`, rebuild, and attach the versioned setup EXE to the matching release. Users update by running the newer installer. Setup asks Windows to close the running installed copy and waits for it to exit before replacing files. Setup reuses the install folder, pack choices, export folder, and Start-menu shortcut. It also lets users move the installation or change packs, preserves settings and favorites, and blocks downgrades.

Run the setup EXE and open NullGlyph from the Start menu. Use **Apps → Installed apps** to uninstall it, or use **Uninstall NullGlyph** in the Start menu when setup cannot register with Windows Settings. Exit NullGlyph from its notification-area icon before updating or uninstalling. Uninstalling keeps settings and favorites in `%LOCALAPPDATA%\NullGlyph`.

## Publish updates

The private `iAmChump/NullGlyph` repository holds the source. GitHub Actions builds a Windows installer when a matching version tag is pushed and publishes only the installer and `latest.json` to the public `iAmChump/NullGlyph-Downloads` repository. Initialize the public downloads repository with a README. Create a fine-grained GitHub token scoped to that downloads repository with **Contents: Read and write**, and save it as the **`NULLGLYPH_RELEASE_TOKEN`** Actions secret in the private source repository.

To publish, bump `Version` in `NullGlyph.csproj`, commit the changes, and run `installer\Publish-Release.cmd`. For a one-click Android Studio action, add an External Tool named **Publish NullGlyph** under **Settings → Tools → External Tools**. Use `cmd.exe` as the program, `/d /c installer\Publish-Release.cmd` for arguments, and `$ProjectFileDir$` as the working directory. Open the NullGlyph project folder in Android Studio so the macro resolves to this folder. Run **Tools → External Tools → Publish NullGlyph** for releases. Follow the **Publish NullGlyph** run in the private repository’s Actions tab.

Installers from 1.3.0 onward check for updates when the app opens. The in-app Install button downloads the versioned installer, verifies its SHA-256 digest against the manifest, then opens setup. Users on older versions install 1.3.0 once to get update notifications.
