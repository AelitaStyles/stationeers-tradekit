# Stationeers Trade Kit (`Stationeers.TradeKit`)

Shared source-only library for Stationeers mods adding custom orbital traders, licence-gated purchases, firmware floppy disks, and per-fabricator firmware unlock systems.

## Features

- `TraderRegistrationHelper` and `TraderRegistrationOptions`: Idempotent trader creation and cross-mod merge support (`SharedSmugglerTraderId`).
- `TraderPurchaseGate`: Declarative Trader UI overlay and authoritative server purchase gating behind custom licences or clearances.
- `FirmwareDiskPrefabHelper`: Clones vanilla `ItemDataDisk` into tinted or custom-mesh firmware floppy prefabs.
- `FabricatorFirmwareTracker<TFabricator>` and `FabricatorFirmwareHelper`: Per-fabricator unlock persistence, flashing deadlines, join snapshots, and recipe filtering.
- `DiegeticFirmwareUploadBridge`: Soft-dependency bridge to Delightful Diegetics' firmware-upload monitor overlay.
- `FabricatorFlashMessageBase<TFabricator>`: Shared `INetworkMessage` base with server range, power, held-disk, and authorisation validation.
- `FabricatorFirmwarePatchRegistrar<TFabricator>`: Shared Harmony hook registrar for fabricator recipe gating, disk-attack flashing, save/load, and destroy cleanup.

## Usage

Import `StationeersModKit.props`, `StationeersPrefabKit.props`, and `StationeersTradeKit.props` in your mod `.csproj`.
