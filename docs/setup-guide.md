# Setup guide: Unity 6.3 and Visual Studio 2022

This guide takes you from a PC without the Unity Editor to a running `EscapeFromPlanetX.exe`.

**What you need**

| | |
|---|---|
| Windows | Windows 10 21H1 or newer, or Windows 11 |
| Memory | 8 GB or more |
| Graphics | A card that supports DirectX 11 or 12, with current drivers |
| Disk space | About 15 GB free: 4 GB download, 8 GB installed, plus the project's cache |
| Unity version | **6000.3.31f1** (this is "Unity 6.3 LTS") |
| Visual Studio | 2022, any edition, with the **Game development with Unity** workload |

**What does what**

- **Unity Editor** runs the game while you develop, and builds the `.exe`.
- **Visual Studio** is where you read, edit and debug the C# code. It checks the code for errors, but it cannot
  produce the game's `.exe` by itself. [Step 7](#7-build-the-exe) explains this.

---

## 1. Update Unity Hub

Unity Hub installs editors and manages your licence. Your PC has version 2.4.4, which is very old. Replace it:

1. Close Unity Hub. Check for its icon near the clock too: right-click it and choose **Quit**.
2. Open Windows **Settings > Apps > Installed apps**, find **Unity Hub 2.4.4** and uninstall it.
3. Go to <https://unity.com/download> and download Unity Hub for Windows.
4. Open the downloaded file and follow the steps.

If the download is an `.msix` file and nothing happens when you open it, install it from PowerShell instead
(put in the real path):

```powershell
Add-AppxPackage -Path "C:\Users\YOU\Downloads\UnityHubSetup.msix"
```

## 2. Sign in and get the free licence

1. Start Unity Hub and sign in. Create a Unity account if you do not have one.
2. Signing in normally activates a free **Personal** licence. To check, open the **Settings** (gear) icon and choose
   **Licenses**.
3. If the list is empty, choose **Add license > Get a free personal license**, read the terms and accept them.

Unity Personal has conditions, including an income limit. Read the terms on Unity's site if you plan to sell the game.

## 3. Install Unity 6.3

Use the same version as the project, **6000.3.31f1**.

**Quick way:** press `Win + R`, paste this and press Enter. Unity Hub opens with the right version selected.

```text
unityhub://6000.3.31f1/52445af23368
```

**Or by hand:**

1. In Unity Hub choose **Installs > Install Editor**.
2. Look for **6000.3.31f1** under **Official releases**. If it is not there, open the **Archive** tab and search for it.
3. Choose **Install**.

When Unity Hub asks which modules to add:

- **Microsoft Visual Studio Community 2026: untick it.** You already have Visual Studio 2022.
- Everything else is optional. Building for Windows works without extra modules.
- **Windows Build Support (IL2CPP)** is only needed if you later want that kind of build.

Then wait for the download and approve the Windows prompt if one appears.

> **A newer 6000.3 version also works.** Unity asks to upgrade the project when you open it, and that is safe within
> 6000.3. Avoid 6000.4 or later for now, because larger jumps can change or remove features the project uses.

## 4. Check Visual Studio 2022

When this guide was written, your PC already had Visual Studio Community 2022 (17.14) with the Unity workload, so you can
probably skip this step. To check, or to set up another PC:

1. Open **Visual Studio Installer** from the Start menu.
2. Next to Visual Studio 2022 choose **Modify**.
3. On the **Workloads** tab tick **Game development with Unity**.
4. In the details on the right, leave the optional **Unity Hub** unticked. You installed it in step 1.
5. Choose **Modify** and wait.

## 5. Open the project

1. In Unity Hub choose **Projects > Add > Add project from disk**.
2. Select the folder `escape-from-planetx`. This is the one that contains `Assets`, `Packages` and `ProjectSettings`.
3. Click the project to open it.

The first start takes several minutes while Unity imports everything. A small setup script in the project then:

- creates the start scene `Assets/Scenes/Main.unity` and adds it to the build
- sets the application icon

If either is missing later, run **Planet X > Repair Project Setup** from Unity's menu bar.

**Try the game now:** press the **Play** button (▶) at the top. The main menu should appear. Press it again to stop.

> The scene looks empty until you press Play. That is intended: the game builds its world from code when it starts.

### Commit the files Unity creates

Unity adds a small `.meta` file next to every asset, along with the scene, `Packages/packages-lock.json` and more files in
`ProjectSettings`. **These belong in Git.** Commit them after the first start. The `.gitignore` already leaves out what
does not belong, such as `Library` and `Builds`.

## 6. Connect Visual Studio 2022

### Choose it as Unity's code editor

1. In Unity open **Edit > Preferences > External Tools**.
2. Set **External Script Editor** to **Visual Studio Community 2022**.
3. If it is not listed, choose **Browse...** and select:

   ```text
   C:\Program Files\Microsoft Visual Studio\2022\Community\Common7\IDE\devenv.exe
   ```

4. Click **Regenerate project files**.

### Open the code

Choose **Assets > Open C# Project** in Unity. Visual Studio opens the solution with these projects:

| Project | Contents |
|---|---|
| `PlanetX.Core` | The game rules. Plain C#, no Unity code. |
| `PlanetX.Net` | Finding, hosting and joining games on the LAN |
| `PlanetX.Game` | Graphics, camera, controls and interface |
| `PlanetX.Editor` | Project setup and the build menu |
| `PlanetX.Tests` | Automated tests |

Always open the solution this way. Unity creates the `.sln` and `.csproj` files, and overwrites any change made to them.
Add new scripts inside the `Assets` folder; Unity picks them up on its own.

### Compile in Visual Studio

Choose **Build > Build Solution** (`Ctrl + Shift + B`). This checks all the code, and the **Error List** shows any
problems. Expect `Build succeeded`.

When you save a script and go back to Unity, Unity compiles it again. The result appears in **Window > General > Console**.

### Run and debug from Visual Studio

1. Set a breakpoint, for example on the first line of `Tick()` in `Assets/Scripts/Core/Simulation.cs`.
2. Click **Attach to Unity** in the toolbar. If Unity asks to enable debugging, accept it.
3. Go to Unity and press **Play**. Visual Studio stops at your breakpoint.

To have Visual Studio press Play for you, open the small arrow next to **Attach to Unity** and choose
**Attach to Unity and Play**.

## 7. Build the .exe

Visual Studio compiles the scripts into libraries. Only Unity can combine them with the shaders, icon and game engine into
a program, so the `.exe` always comes from Unity.

**From the menu:** choose **Planet X > Build Windows Game**. When it finishes, the folder with the game opens:

```text
Builds\Windows\EscapeFromPlanetX.exe
```

To give the game to someone, send the **whole** `Builds\Windows` folder. The `.exe` does not run alone.

**From the command line**, including Visual Studio's own terminal (**View > Terminal**): close the Unity Editor first, then
run this in the project folder:

```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.3.31f1\Editor\Unity.exe" -batchmode -quit -projectPath . -executeMethod PlanetX.Editor.BuildGame.CommandLine -logFile build.log | Out-Null
```

It prints nothing. Look at the end of `build.log` for `Built Builds/Windows/EscapeFromPlanetX.exe`.

**To build with one click in Visual Studio:** choose **Tools > External Tools > Add** and fill in:

| Field | Value |
|---|---|
| Title | `Build Planet X` |
| Command | `C:\Program Files\Unity\Hub\Editor\6000.3.31f1\Editor\Unity.exe` |
| Arguments | `-batchmode -quit -projectPath "$(SolutionDir)." -executeMethod PlanetX.Editor.BuildGame.CommandLine -logFile -` |
| Use Output window | ticked |

**Tools > Build Planet X** then builds the game, as long as the Unity Editor is closed.

## 8. Run the tests

- **In Unity:** open **Window > General > Test Runner**, choose the **EditMode** tab and click **Run All**.
- **In Visual Studio:** open **Test > Test Explorer** and run them there. Unity must be open.

## 9. Play on a LAN

1. Build the game again and copy the **whole** `Builds\Windows` folder to every PC. All of them need the same build.
2. On one PC, choose **New expedition**, tick **Open this game to the local network** and click **Start**. In a running
   game, press Esc and choose **Open to LAN** instead.
3. Windows may ask whether the game may use the network. Allow **private networks**.
4. On the other PCs, choose **LAN games**. The game appears within a few seconds. Click **Join**.

To try it on one PC, start `EscapeFromPlanetX.exe` twice.

**The game is not in the list, or the host does not answer**

- Both PCs must be on the same network. Guest Wi-Fi often keeps devices apart, and a VPN can get in the way.
- On both PCs, check **Settings > Network & internet**, open your connection and make sure it is a **Private network**.
- On both PCs, search the Start menu for **Allow an app through Windows Firewall** and check that the game is ticked under
  **Private**. It uses UDP port 47810 to find games and TCP port 47811 to play.
- Try the address: the host presses Esc to see it, and you type it under **LAN games**.

## 10. Make an installer

You need the **HeatWave for VS2022** extension in Visual Studio. The first build downloads WiX 5 from NuGet.

1. For a new release, raise the version in Unity: **Edit > Project Settings > Player > Version**. Use three numbers, for
   example `0.2.0`, and save with **File > Save Project**.
2. In Unity, choose **Planet X > Build Windows Game**.
3. In Visual Studio, open `Installer\Installer.sln` and choose **Build > Build Solution**. It takes about a minute.

The result is one file you can give to others:

```text
Installer\bin\x64\Release\EscapeFromPlanetX-Setup.msi
```

It installs the game for all users, adds shortcuts and allows LAN games through Windows Firewall on private networks. A
newer version replaces the old one. Uninstalling keeps settings and action logs.

Keep the installer in its own solution. Unity overwrites `escape-from-planetx.sln`.

**The build stops with a message about the Unity build**
The game was never built, or the scripts or the version changed after the last build. Do step 2 again.

**Windows warns about an unknown publisher**
The installer is not signed. Click **More info > Run anyway**. Only a paid code-signing certificate removes the warning.

---

## Troubleshooting

**Errors about `UnityEngine.Input`, or the keyboard and mouse do nothing**
The game uses Unity's Input Manager. Open **Edit > Project Settings > Player > Other Settings**, set
**Active Input Handling** to **Input Manager (Old)** or **Both**, and let Unity restart. A notice that this system is
older is harmless.

**Everything is bright pink**
A shader failed to compile. Click the two files in `Assets/Resources/Shaders` and read the message in the Inspector.

**`UnityEngine` is underlined in red in Visual Studio**
Close Visual Studio. In Unity click **Edit > Preferences > External Tools > Regenerate project files**, then
**Assets > Open C# Project**. Also check that the Unity workload is installed (step 4).

**"Attach to Unity" is missing**
The Unity workload is missing (step 4), or the solution was not opened from Unity (step 6).

**Unity says it will enter Safe Mode**
There is a compile error in a script. Choose **Enter Safe Mode**, read the Console and fix the first error listed.

**"It looks like another Unity instance is running with this project open"**
Close the Unity Editor before you build from the command line.

**Package errors on the first start**
Unity needs the internet once to fetch two packages. Check your connection or proxy, then reopen the project.

**Strange errors that do not go away**
Close Unity, delete the `Library` folder in the project and open it again. Unity rebuilds that folder. Nothing you made
is stored in it.

**Windows Firewall asks about the game**
That happens only if you open **LAN games** or open your own game to the LAN. Allow it on private networks to play
together. If you play alone, you can refuse.

---

*Sources: [Unity Hub manual](https://docs.unity.com/en-us/hub),
[Unity 6.3 system requirements](https://docs.unity.com/en-us/engine/6000.3/manual/get-started/install-and-upgrade/getting-started-installing-unity/system-requirements),
[Visual Studio Tools for Unity](https://learn.microsoft.com/en-us/visualstudio/gamedev/unity/get-started/getting-started-with-visual-studio-tools-for-unity).
Menu names can differ slightly between versions.*
