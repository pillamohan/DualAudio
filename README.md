# DualAudio 2.0 · Two or three audio outputs for Windows

Play the same sound from Chrome, games and desktop apps on **two or three Bluetooth headphones, earbuds or speakers at once**. You can also mix Bluetooth, wired and USB devices. A third device is optional.

**[Download DualAudio.exe for Windows](https://github.com/pillamohan/DualAudio/releases/download/v2.0.0/DualAudio.exe)** · [Website](https://pillamohan.github.io/DualAudio/) · [Release notes and other downloads](https://github.com/pillamohan/DualAudio/releases/tag/v2.0.0) · [SHA-256 checksums](https://github.com/pillamohan/DualAudio/releases/download/v2.0.0/SHA256SUMS.txt)

Windows 10 (1903+) and Windows 11 x64 · .NET Framework 4.8 or newer · No extra audio driver

**Run `DualAudio.exe`** directly or extract the portable ZIP first. For a Start menu shortcut, use `DualAudio-x64.msi`. The 2.0.0 builds are unsigned. Windows may show an unknown publisher warning. You can inspect the source and [build locally](#build).

## Start listening

1. Connect two or three devices. Confirm that each appears under **Windows Settings → System → Sound → Output**. Select a stereo profile when Windows offers a choice.
2. Make one of your listening devices the default Windows output and play something through it. Leave **System audio** on **Windows default** in DualAudio.
3. Select two different devices in **Output 1** and **Output 2**. For a third listener, turn on **Use output 3** and select another device. Connecting a device alone does not add it to the group.
4. Pause your media and set a comfortable volume. Select **Test both** or **Test all three**. With automatic alignment enabled, the tone also helps calibrate the outputs for this session.
5. Click **Start Dual Audio** and resume your media. With three slots enabled, any two connected selections are enough to start, provided the source is available. You can add or remove the third output during playback.

![DualAudio 2.0 with three Bluetooth earbuds connected and separate volume, delay and test controls](docs/dualaudio.png)

See the [Windows 11 Bluetooth setup guide](https://pillamohan.github.io/DualAudio/how-to-connect-two-bluetooth-headphones-to-windows-11/) or [compare audio splitters for Windows](https://pillamohan.github.io/DualAudio/windows-audio-splitter/) for more help.

### Fine-tune the sound

- **Hear an echo?** Start with all delays at zero and automatic alignment on. Try the slowest device as the Windows default and repeat the group test. DualAudio can add 0–500 ms to an early copy. Windows controls the direct output, so DualAudio cannot delay that path or make a late copy play earlier than its hardware allows.
- **Hear sound from an extra speaker?** Windows continues playing through the source. Choose one of the listening devices as the default and keep the app on **Windows default**.
- **Hear only one device?** Check the other devices in Windows Sound settings, test their individual outputs and check your player's output assignment. **Audio detected** means that samples have reached the router.
- **Want to keep listening in the background?** Minimize the app to the tray. Select **Stop Dual Audio** to end mirroring. The original Windows playback continues.

[Report a problem](https://github.com/pillamohan/DualAudio/issues/new) with your Windows version, device models, buffer setting and what you heard. Remove personal information from screenshots or logs before attaching them.

### Choose a routing mode

| Source selection | What you hear | Available controls |
| --- | --- | --- |
| The Windows mix on one selected device | Windows plays that output once. DualAudio sends its loopback mix to the other selected devices. | Direct volume is the Windows endpoint master. Timing on the direct path belongs to Windows. Each copy has its own gain and 0–500 ms of added delay. |
| A separate playback endpoint | The source remains audible, plus two or three independent copies. Applications must actually play to the selected source. | All copies have independent gain, drift correction and 0–500 ms delay. |
| A verified silent virtual endpoint, if installed separately | Two or three independently controlled physical outputs, with applications playing to the virtual endpoint. | Same controls as a separate source. No virtual driver is included. |

The **Windows volume** slider changes the selected device’s system-wide master only when you move it or move a linked volume slider. It never automatically unmutes a device. A **Volume** slider scales DualAudio’s copy, on top of that endpoint’s existing Windows volume. Link volumes makes slider changes affect all enabled outputs. Different headsets can sound different at the same percentage. Mute behavior in loopback depends on the driver.

**Settings** controls startup, tray behavior, selection persistence, reconnection, format, buffer size, clock correction and logging. Changes apply immediately. A format or buffer change restarts the clients. The sample rate and format describe the stream sent to Windows. The Bluetooth codec is negotiated by Windows. Minimize to keep running in the tray. Right-click the tray icon for Pause, Resume, Open and Exit. Closing the window exits. Startup opens in the tray with routing stopped.

### Reconnecting

The device list refreshes about every two seconds. A disappeared output stays selected and the other outputs continue if the source is still available. The interrupted path can be restored automatically by endpoint ID. **Reconnect** retries a client or releases a manual hold. If the physical Bluetooth link is down, reconnect it in Windows Bluetooth settings first. **Select another** opens the affected selector. Re-pairing can produce a new ID. If the disappearing endpoint was also the source, Windows must move playback to a usable endpoint before there is audio to mirror again. The default-source mode follows that change. A pinned source waits for that device.

## Installation and removal

Exit DualAudio 1.x before starting 2.0. Existing selections, levels and delays carry forward. The third output starts off for users upgrading from 1.x. To keep a copy of your previous preferences, back up `%LOCALAPPDATA%\DualAudio\settings.xml` before the first run.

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
| tests | Two-device proof of concept, two- and three-output timing verification, simulated clocks, UI and MSI checks |
| installer, driver | Per-user MSI build and optional driver architecture |

### Audio design

Microsoft documents [WASAPI loopback](https://learn.microsoft.com/en-us/windows/win32/coreaudio/loopback-recording) as capture of one render endpoint’s shared mix. A render client by itself does not capture system audio. DualAudio starts an IAudioClient with LOOPBACK on the source, drains IAudioCaptureClient packets, and fans the same stereo samples into a separate bounded timestamped history for each mirror. A selected source is never also a mirror destination. Each destination has an independent IAudioRenderClient worker. Adding or dropping a mirror leaves the other timelines in place. Threads wait on audio events with timed fallbacks. Streams are reopened on invalidation, and device scans and master volume calls run away from the UI.

The source uses its native mix format. Mono is duplicated. Stereo float has a fast copy path. Common multichannel layouts receive a simple stereo downmix. Client format conversion uses [Windows shared-mode conversion](https://learn.microsoft.com/en-us/windows/win32/coreaudio/audclnt-streamflags-xxx-constants) as needed. The sample reader interpolates fractional positions for rate mismatch and drift. No exclusive-mode access is requested.

[Capture packet timestamps](https://learn.microsoft.com/en-us/windows/win32/api/audioclient/nf-audioclient-iaudiocaptureclient-getbuffer) are correlated with the local performance counter. The source measures the timestamp lead of incoming packets. Each mirror estimates presentation times using the [WASAPI device clock](https://learn.microsoft.com/en-us/windows/win32/api/audioclient/nf-audioclient-iaudioclock-getposition) and the number of frames submitted. A rolling sequence of medians reduces startup jitter. If the clock is unavailable, the engine falls back to ordinary buffering. With alignment enabled, the explicit tone test briefly checks each local output mix for the diagnostic signal. When a reliable measurement is available, the engine remembers extra processing latency for that endpoint until the app closes. The test does not record audio to disk or read a microphone. Alignment adds time to faster outputs. A direct stream sets a lower bound on achievable delay. Queued WASAPI frames estimate the next write position. A smoothed error adjusts each reader by at most 1,800 parts per million. Large errors or a changed manual delay reset the read position. Two-second circular histories tag each frame to prevent stale replay. Missing frames yield silence. Underruns, overruns, discontinuities and timing resets are counted.

### Diagnostics and testing

Turn on diagnostic logging in Settings and use **Open log folder**. The log includes routing state, detected device changes, errors and timing statistics. Settings live in settings.xml. To reset, exit the app and rename that file. Logs rotate at roughly 1 MiB. No microphone is opened. Debug with Visual Studio by attaching to DualAudio.exe, using the Debug configuration and breaking on thrown COMException in the audio workers. Device invalidation (0x88890004) often means a profile, format or endpoint changed. A device-in-use error can mean an exclusive-mode application holds it. Increase buffer size for dropouts. If the wrong mix is mirrored, check per-app output assignment in Windows Volume mixer.

The following hardware checks play quiet diagnostic beeps. Pause other applications for accurate results and close the running router before measuring. Tests with `-Dual` also sound the internal speaker. They never change the Windows default or volume.

```powershell
.\tests\Probe.ps1 list
.\tests\Probe.ps1 bt
.\tests\RouteTest.ps1 -Calibrate
.\tests\RouteTest.ps1 -Three -Calibrate
.\tests\RouteTest.ps1 -Three -DirectLast -Calibrate -Timing
.\tests\RouteTest.ps1 -Dual -Delay
.\tests\RouteTest.ps1 -Dual -Resample -Pcm
.\Build.ps1 -Preview
.\build\Preview.exe smoke
.\build\Preview.exe three
```

The original probe checks a 733 Hz burst in two renderers. RouteTest sends one burst **only to the source** and checks for that same signal in each selected playback mix.

- `-Three` requires three distinct Bluetooth outputs. The default is two.
- `-DirectLast` uses the last selected endpoint as the source instead of the first. `-Dual` uses an internal source and mirrors to every selected output.
- `-Calibrate` runs a group tone test before the routing check. `-Timing` prints intermediate measurements.
- `-Delay` adds 60, 120 and 180 ms to mirrored slots 1, 2 and 3 respectively. `-Resample -Pcm` selects 44.1 kHz 16-bit output.
- Exit code 2 means there are too few Bluetooth devices. Exit code 4 means the measured signal or timing is outside the test tolerance. The timing check compares observed offsets with predicted offsets, which can be nonzero.

The UI smoke tests use live endpoints with simulated device removal and return. VerifyMsi extracts the installer into the build folder and compares the payload hash without installing the product.

### Measurements and limitations

On the test PC, the same signal reached the OnePlus Nord Buds 2r and realme Buds Air6 in two-device mode and all three mixes with realme Buds Air8 added. The following measurements came from individual three-device runs with calibration and a 70 ms buffer.

| Source | OnePlus Nord Buds 2r | realme Buds Air6 | realme Buds Air8 |
| --- | ---: | ---: | ---: |
| OnePlus Nord Buds 2r | Direct | +187.8 ms | +188.2 ms |
| realme Buds Air8 | +39.3 ms | +38.3 ms | Direct |

These are Windows mix timestamps relative to the direct source. Sound at the earpieces may differ. Timing can change on reconnect. Physical radio disconnects, long-duration stability, Windows 10 and a full installed-product upgrade were not verified in these runs.

Bluetooth adapter capacity, firmware buffering, codecs and hands-free microphone profiles can affect timing, fidelity and the number of devices Windows can play to simultaneously. Start with a 70 ms buffer and adjust by ear. Classification uses Windows topology, form factor and name hints. Unusual adapters can be misidentified. Protected content, exclusive streams and sound directed to a different endpoint may be absent. A separate audible source continues to play. A future signed silent endpoint could give DualAudio timing control over every physical output.