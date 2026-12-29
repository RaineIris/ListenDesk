# Testing ListenDesk

Windows 10/11 x64. Build and prepare the runtime in a disposable directory as described in the README. The tests use synthetic text and do not need personal documents.

```powershell
.\build-tests.ps1 -Suite DragRegionQA
.\qa-build\DragRegionQA.exe

.\build-tests.ps1 -Suite CacheQA
Copy-Item .\qa-build\CacheQA.exe .\dist\
.\dist\CacheQA.exe real

.\build-tests.ps1 -Suite TimelineQA
Copy-Item .\qa-build\TimelineQA.exe .\dist\
.\dist\TimelineQA.exe (Join-Path $PWD "qa-visual")
```

The drag test runs without an online TTS connection. The real cache and timeline tests use the online Edge service and generate synthetic audio. To exercise injected network failures, first copy the built app and its runtime to a disposable QA directory, then replace **only that copy's** edge/edge_bridge.py with the corresponding script under test-fixtures (cache-bridge.py or recovery-bridge.py). Compile the corresponding suite, copy its executable into the QA directory and run it there. The cache test takes no arguments for the synthetic large-cache scenario. Never substitute a test bridge into a real user installation.

The current public-source candidate was compiled in both independent/source-build and official-release configurations. Verified 22 drag-region checks, 23 timing, seeking and playback checks, and the 12-segment real network cache test (all segments reached 100%). Network timing may differ across devices.

FirstUpdate.cs is the source of the one-time migration utility for older versions; it is not needed for fresh installations. It relies on a previously signed publisher release manifest and matching assets, which are not signing credentials.
