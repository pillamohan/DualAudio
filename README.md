# DualAudio · Free audio splitter for Windows

Play the same sound from Chrome, games and desktop apps on **two Bluetooth headphones, earbuds or speakers at once**. DualAudio copies the Windows audio mix to a second output with separate volume and delay controls. You can also pair Bluetooth with wired or USB headphones.

**[Download DualAudio.exe](https://github.com/pillamohan/DualAudio/releases/latest/download/DualAudio.exe)** · [Website](https://pillamohan.github.io/DualAudio/) · [MSI installer](https://github.com/pillamohan/DualAudio/releases/latest/download/DualAudio-x64.msi) · [Portable ZIP](https://github.com/pillamohan/DualAudio/releases/latest/download/DualAudio-portable-x64.zip) · [All releases](https://github.com/pillamohan/DualAudio/releases) · [SHA-256 checksums](https://github.com/pillamohan/DualAudio/releases/latest/download/SHA256SUMS.txt)

Windows 10 (1903+) and Windows 11 x64 · .NET Framework 4.8 or newer · No extra audio driver

> **First run**  
> Open `DualAudio.exe` directly, use the MSI for a Start menu shortcut, or extract the portable ZIP. The builds are unsigned. Windows may show an unknown publisher warning. You can inspect the source and [build locally](#build).

## Start listening

[Compare Windows audio splitters](https://pillamohan.github.io/DualAudio/windows-audio-splitter/) to choose between DualAudio, Windows 11 Shared Audio, a Chrome tab extension and Voicemeeter. For browser playback, see [how to play Chrome audio on two headphones](https://pillamohan.github.io/DualAudio/windows-audio-splitter/#chrome).

[How to connect two Bluetooth headphones to Windows 11](https://pillamohan.github.io/DualAudio/how-to-connect-two-bluetooth-headphones-to-windows-11/) covers pairing, Windows Shared Audio, DualAudio setup and fixes for one silent pair.

1. Connect both devices and confirm that each appears in **Windows Settings → System → Sound → Output**. Select a stereo profile when Windows offers a choice.
2. Make one of the two devices the Windows default. This keeps the sound on those two devices.
3. Open DualAudio, leave **System audio** on **Windows default**, and pick a different device in each output card.
4. Start at a comfortable volume. Select **Test both** to hear a short tone, then **Start Dual Audio**. Play audio in any app that uses the default output.

![DualAudio showing two connected Bluetooth earbuds, volume controls, delay settings, and the Start Dual Audio button](docs/dualaudio.png)

### Fine-tune the sound

- **Hear an echo?** Start with both delays at zero and automatic alignment on. If the mirrored output plays first, add a little delay to that output and repeat the test. If it plays late, reduce the buffer or swap the Windows default. Windows controls the timing of the direct output.
- **Hear sound from a third speaker?** Windows continues playing through the source. Choose one of the two listening devices as the default and keep the app on **Windows default**.
- **Hear only one device?** Check that both are connected in Windows, that the second is unmuted, and that your player uses the selected source. **Audio detected** means that samples have reached the router.
- **Want to keep listening in the background?** Minimize the app to the tray. Select **Stop Dual Audio** to end mirroring. The original Windows playback continues.

[Report a problem](https://github.com/pillamohan/DualAudio/issues/new) with your Windows version, device models, buffer setting and what you heard. Remove personal information from screenshots or logs before attaching them.

### Choose a routing mode

| Source selection | What you hear | Available controls |
| --- | --- | --- |
| The Windows mix on one selected device | Windows plays that output once. DualAudio sends its loopback mix to the other device. | Direct volume is the Windows endpoint master. Timing on the direct path belongs to Windows. The copy has its own gain and 0–500 ms of added delay. |
| A separate playback endpoint | The source remains audible, plus two independent copies. Applications must actually play to the selected source. | Both copies have independent gain, drift correction and 0–500 ms delay. |
| A verified silent virtual endpoint, if installed separately | Two independently controlled physical outputs, with applications playing to the virtual endpoint. | Same controls as a separate source. No virtual driver is included. |

The **Windows volume** slider changes the selected device’s system-wide master only when you move it or move its linked partner. It never automatically unmutes a device. A **Volume** slider scales DualAudio’s copy, on top of that endpoint’s existing Windows volume. Link volumes makes slider changes affect both. Different headsets can sound different at the same percentage. Mute behavior in loopback depends on the driver.

**Settings** controls startup, tray behavior, selection persistence, reconnection, format, buffer size, clock correction and logging. Changes apply immediately. A format or buffer change restarts the clients. The sample rate and format describe the stream sent to Windows. The Bluetooth codec is negotiated by Windows. Minimize to keep running in the tray. Right-click the tray icon for Pause, Resume, Open and Exit. Closing the window exits. Startup opens in the tray with routing stopped.

### Reconnecting

The device list refreshes about every two seconds. A disappeared output stays selected and the remaining path continues if its source is still available. The interrupted path can be restored automatically by endpoint ID. **Reconnect** retries a client or releases a manual hold. If the physical Bluetooth link is down, reconnect it in Windows Bluetooth settings first. **Select another** opens the affected selector. Re-pairing can produce a new ID. If the disappearing endpoint was also the source, Windows must move playback to a usable endpoint before there is audio to mirror again. The default-source mode follows that change. A pinned source waits for that device.

## Installation and removal

- Portable use requires the EXE alone. The portable ZIP includes this guide. No admin rights, internet connection or audio-routing package are needed.
- The per-user MSI places the program under `%LOCALAPPDATA%\Programs\DualAudio` and creates a Start menu shortcut. Exit any running portable or installed copy before changing versions. The MSI uses standard Windows Installer actions. It does not automatically launch the app.
- Turn off **Start with Windows** before moving or removing the executable. That setting uses the current user’s Run entry named DualAudio. Remove the MSI through Settings → Apps → Installed apps, or remove the portable file. User preferences and logs stay in `%LOCALAPPDATA%\DualAudio`.
- Driver installation is unnecessary. **Use DualAudio as Windows default output** remains unavailable without a separately installed virtual render endpoint. See [the driver design](driver/README.md) in the source package. The app will direct users to Windows Sound settings for default selection if a matching endpoint exists.

## Build

Extract the source ZIP. From Windows PowerShell or PowerShell 7 in the extracted directory, run these commands.

```powershell
.\Build.ps1 -Configuration Debug -Test
.\Build.ps1 -Configuration Release -Test -Preview -Package
.\tests\VerifyMsi.ps1
```

The build uses the x64 C# compiler and WPF assemblies under the Windows .NET Framework v4.0.30319 directory. The directory name is shared by Framework 4.x. .NET Framework 4.8 is recommended. Windows Installer, MakeCab, and PowerShell Compress-Archive are used for packaging. The app has no NuGet or external runtime package dependencies. Visual Studio users can open **DualAudio.csproj** with the .NET desktop workload and 4.8 targeting pack. The command-line build is the tested release path.

Debug emits symbols under `build\Debug`. Release emits optimized x64 code under `build\Release`. The package step creates `dist\DualAudio.exe`, the MSI, two ZIP archives, and SHA256SUMS.txt. Package identities, version, install directories and action sequences are in `installer\MakeMsi.cs`. Update the product version and package/product identities appropriately before releasing a new version. The included icon can be regenerated with `installer\MakeIcon.ps1`.

### Project layout

| Location | Purpose |
| --- | --- |
| src/App.cs, src/Settings.cs | Application lifetime, single instance, XML preferences, startup, rotating log |
| src/UI | WPF views, endpoint selection, settings and tray menu |
| src/Audio/CoreAudio.cs, Devices.cs | x64 COM declarations, MMDevice inventory, topology and endpoint volume |
| src/Audio/Streams.cs | Shared WASAPI loopback, PCM and float conversion, render streams, test signal |
| src/Audio/Timeline.cs | Per-output sample history, missing-frame protection, clock and delay calculations |
| src/Audio/Workers.cs, Router.cs | Dedicated audio threads, routing changes, fault recovery and tests |
| tests | Two-device proof of concept, timing verification, simulated clocks, UI and MSI checks |
| installer, driver | Per-user MSI build and optional driver architecture |

### Audio design

Microsoft documents [WASAPI loopback](https://learn.microsoft.com/en-us/windows/win32/coreaudio/loopback-recording) as capture of one render endpoint’s shared mix. Opening two render clients alone supplies neither with system audio. DualAudio starts an IAudioClient with LOOPBACK on the source, drains IAudioCaptureClient packets, and fans the same stereo samples into two bounded timestamped histories. A selected source is never also a mirror destination. For two other destinations, separate IAudioRenderClient workers each read a timeline. Threads wait on audio events with timed fallbacks. Streams are reopened on invalidation, and device scans and master volume calls run away from the UI.

The source uses its native mix format. Mono is duplicated. Stereo float has a fast copy path. Common multichannel layouts receive a simple stereo downmix. Client format conversion uses [Windows shared-mode conversion](https://learn.microsoft.com/en-us/windows/win32/coreaudio/audclnt-streamflags-xxx-constants) as needed. The sample reader interpolates fractional positions for rate mismatch and drift. No exclusive-mode access is requested.

[Capture packet timestamps](https://learn.microsoft.com/en-us/windows/win32/api/audioclient/nf-audioclient-iaudiocaptureclient-getbuffer) are correlated with the local performance counter. A short startup measurement of each mirror’s loopback packet times estimates positive device presentation lead. A median suppresses outliers. The monitoring stream closes after calibration. No mirror samples feed back into the source. If that timing measurement is unavailable, the engine uses ordinary buffering. Alignment adds time to faster outputs. A direct stream sets a lower bound on achievable delay. Queued WASAPI frames estimate the next write position. A smoothed error adjusts each reader by at most 1,800 parts per million. Large errors or a changed manual delay reset the read position. Two-second circular histories tag each frame to prevent stale replay. Missing frames yield silence. Underruns, overruns, discontinuities and timing resets are counted.

### Diagnostics and testing

Turn on diagnostic logging in Settings and use **Open log folder**. The log includes routing state, detected device changes, errors and timing statistics. Settings live in settings.xml. To reset, exit the app and rename that file. Logs rotate at roughly 1 MiB. No microphone is opened. Debug with Visual Studio by attaching to DualAudio.exe, using the Debug configuration and breaking on thrown COMException in the audio workers. Device invalidation (0x88890004) often means a profile, format or endpoint changed. A device-in-use error can mean an exclusive-mode application holds it. Increase buffer size for dropouts. If the wrong mix is mirrored, check per-app output assignment in Windows Volume mixer.

The following hardware checks play quiet diagnostic beeps. Pause other applications for accurate results and close the running router before measuring. The dual-source tests also sound the internal speaker. They never change the Windows default or volume.

```powershell
.\tests\Probe.ps1 list
.\tests\Probe.ps1 bt
.\tests\RouteTest.ps1
.\tests\RouteTest.ps1 -Dual -Delay
.\tests\RouteTest.ps1 -Dual -Resample -Pcm
.\Build.ps1 -Preview
.\build\Preview.exe smoke
```

The probe opens two renderers and verifies a 733 Hz burst in both loopback streams. RouteTest generates the signal **only on the source** and checks whether the real engine delivers it to both endpoints. The default test uses the first active Bluetooth endpoint. Dual uses an internal source, Delay adds 120 ms, and Resample with Pcm selects 44.1 kHz 16-bit output. Exit 2 means the Bluetooth pair is unavailable. Exit 4 means the measured signal or timing is outside the test tolerance. The UI smoke run uses the real endpoints with an injected device-list removal and return. VerifyMsi performs an administrative extraction into the build folder and compares the payload hash. It does not install the product.

### Measured results and limitations

On Windows build 26300 with realme Buds Air8 and Air6, both endpoint mixes contained the test burst. Before automatic alignment the two-renderer paths differed by about 100 ms. In individual runs with alignment enabled, the measured absolute offsets were 10.6 ms in direct/mirror mode and 20.1 ms in dual-renderer 44.1 kHz PCM mode. The 120 ms manual offset test measured 138.1 ms. These are estimates from Windows timestamps. Microphone measurements at the actual earpieces, physical radio disconnects, long-duration stability, Windows 10 and a full installed-product lifecycle were not verified.

Bluetooth radio capacity, firmware buffering, codec choices and hands-free microphone profile changes can all affect timing, fidelity and availability. Windows may report imprecise timestamps. Start with a 70 ms buffer and adjust by ear. Classification uses Windows topology, form factor and name hints. Unusual adapters can be marked Other or misidentified. Protected content, exclusive streams and sound directed to a different endpoint may be absent. A separate audible source will continue to play. A future signed silent endpoint would give DualAudio full control of both outputs without this extra path.