# What ran on this Mac, 2026-11-30

## Unity EditMode (Unity 6000.3.24f1, batch mode via heavy.sh)

Project: an APFS copy-on-write clone of `~/phone-build-mappolish/Unity` (the store build's project, same Scripts/Tests/Plugins/Packages/
ProjectSettings as `main` 115e4cad3) at `~/unity-clones/fps-settings-1130`, with this branch's `Assets/Scripts`, `Assets/Tests` and
`Assets/Plugins/iOS` synced in.

- Whole suite with this change: **822 tests, 810 passed, 10 failed, 2 skipped.** Compiles with 0 errors.
- All 9 new `GameGraphicsTests` pass: the first-load table, faster chip never lower, preset sizes/effects, phone render scale, TV size
  (4K → 1080), the player's choice wins / auto falls back, applying any preset on phone or TV gives 60 fps, vSync 0, every frame drawn,
  the preset's MSAA and tier, and that no governor/ladder type or method exists any more.
  `PhoneLadderTests` (chip table, tier) and `FrameRate60bEditTests.EveryTargetIsAtLeastSixty` pass.
- The 10 failures, re-run on the **unchanged** store-build code in the same clone: the same 10 fail there too (29 run, 19 passed, 10
  failed). None are from this change:
  - stale hand-clearance tracks (`HeroClearanceTests`), `FourGolfersCanFinishAllHoles…`, three tennis aim tests (`AimSnapsToThreeLanes`,
    `OnlineSwingAims…`, `TheSwingsDirectionPicksTheSide`): known since 11-22;
  - `DreamWorldTests.FogVisibilityIsIndependentOfCameraAndQuality`, `EnvironmentLookTests…("M_Water")`;
  - three that read files by a path relative to the repo, which the clone outside the repo does not have (`HeroAssetRegistryTests`,
    `NetworkViewTests…OneTVFixture`, `TennisLatencyTests…PeakConfirmation`).
- The Editor shows the settings apply: `ApplyingAPresetRunsAtSixtyAndKeepsThePreset` sets each preset on the phone and the TV path and
  reads back `Application.targetFrameRate`, `vSyncCount`, `renderFrameInterval`, `QualitySettings.antiAliasing` and the effects tier.
  (The URP render scale itself is only set on a device: in the Editor the session pipeline copy is null by design, so the scale and TV size
  are covered by the pure `PhoneRenderScale` / `TVSize` tests.)

## Native plugins

`SportsTVLink.mm` and `SportsUnityAppController.mm`: `clang++ -fsyntax-only` (ObjC++, ARC, C++17, iOS 17 SDK) against the exported
trampoline headers of `~/phone-build-mappolish/Unity/Builds/iOS` with Unity's prefix header: 0 errors, 0 warnings (the exported original
`SportsTVLink.mm` as control, also clean). No Unity iOS export or Xcode device build was made.

## Swift (iOS Simulator)

Xcode 27.2, iPhone 17 Pro simulator, `xcodebuild test -project GolfArcade.xcodeproj -scheme GolfArcade` (the app builds clean).

- `GraphicsSettingsTests` (new): **7/7 pass**: always 60, the first-load table row by row (17 Pro Max → Ultra … 11 → Low, simulator →
  High), preset lines, a fresh install is Auto, the player's pick persists across a reopened UserDefaults and wins over the table either
  way, Auto again goes back to the table, junk stored values read as Auto, a faster chip never gets a lower preset.
- `TVLinkMonitorTests` (rewritten): pass. `NewMenuSnapshotTests` 9/9 pass. `TennisMenuSnapshotTests.testTennisCameraSettingsChoicesAndLayout`
  (the Display tab) passes.
- 5 tests fail (10 assertions): `TennisCampaignTests.testLobbyRemoteReachesEveryActionAndRoutesSports`, `.testTipsAndGuideAreComplete…`,
  `TennisMenuSnapshotTests.testLoadingIdlesRespectReducedMotionAndSport`, `.testOnlineCalibrationScreensAndFlow`,
  `.testSportLockerPreviewSwitchesOutfitEquipmentAndBack`. **The same 5 fail with the same 10 assertions on unchanged `main` (62e7e957b)**,
  built and run the same way: not from this change (map→connect routing, a tennis tip over 130 characters, SceneKit preview nodes,
  calibration state, locker sock nodes).
- The whole `GolfArcadeTests` suite was started but stalled for over 10 minutes inside `DailyShareTests` (video export, simulator audio
  "overload" while the Mac's load average was ~1000 from other sessions' builds), so it was stopped; the suites above were run instead.
