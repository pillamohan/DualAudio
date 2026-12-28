# Optional DualAudio Virtual Output

The application runs without a new driver. This directory documents the boundary for a future signed endpoint. It contains no driver binary or INF. There is no driver installation step for this release.

## What changes with a driver

A normal WASAPI loopback stream observes a playback mix that Windows already renders. It cannot hold back the original stream or replace the destination. On build 20348 and later, [process loopback](https://learn.microsoft.com/en-us/samples/microsoft/windows-classic-samples/applicationloopbackaudio-sample/) can exclude the DualAudio process tree, but it still leaves the original path audible. It also covers applications routed to other endpoints. That broader capture is unnecessary for the selected mix. An audio processing object processes a stream inside an existing Windows audio graph. It does not register a new user-selectable playback device by itself.

A production virtual endpoint would let Windows play to a silent software destination. The application would then control all selected physical outputs. Without an active router the virtual destination would be silent, so users need a way to return to their hardware output.

## Separate driver project

1. Use the Windows Driver Kit to implement a software render endpoint and topology. Start with the architecture in Microsoft’s [SysVAD sample](https://learn.microsoft.com/en-us/samples/microsoft/windows-driver-samples/sysvad-virtual-audio-device-driver-sample/). Its simulated loopback generates a tone. Shipping the sample would give the wrong audio.
2. Give the device its own hardware identifier, component identities and stable endpoint name. Expose a stereo shared-mode render path, correctly clocked cyclic buffer, position notifications, and support for sleep, wake, removal and idle. Make the engine’s actual mixed data available through standard loopback. Avoid a synthetic hardware loopback pin. If a pin is exposed, implement actual mixing and timestamped transfer. Respect protected output restrictions.
3. Verify silence, real samples and timing with independent open/close tests, format changes and long-running tests with two and three devices on Windows 10 and 11. Run the appropriate driver and hardware compatibility tests. Use Microsoft’s [driver signing and distribution process](https://learn.microsoft.com/en-us/windows-hardware/drivers/dashboard/driver-signing). Ship the signed catalog, INF, and binary in their own verified installer. No test signing, firmware changes or disabled security settings are part of this app.
4. In Sound settings, select the verified virtual render device as the default. Set the app source to Windows default. The existing capture path accepts it as an ordinary playback endpoint. Choose two or three physical devices as outputs. The settings page detects an active endpoint named **DualAudio Virtual Output** and links to Sound settings for user selection. This name check is a UI convenience and establishes no trust in a driver.
5. Before uninstalling a future driver, select a physical default again and close the router. Provide rollback and driver removal through the separate signed package.

No third-party routing program, undocumented audio policy interface or global device switch is required by the current executable.