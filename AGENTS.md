# Stationeers Trade Kit Agent Notes

Source-only sibling library (`namespace Stationeers.TradeKit;`) layered one-way on top of `stationeers-modkit` and `stationeers-prefabkit`.

## Invariants
- Target compatibility: `net48` (mods) and `net10.0` (pure unit tests). No nullable reference annotations (`?` on reference types) or .NET 5+ APIs.
- Keep `TraderRegistrationHelper.SharedSmugglerTraderId == "CozyContrabandSmuggler"` unchanged for cross-mod smuggler merging.
- `FabricatorFlashMessageBase<TFabricator>` preserves exact wire compatibility via `IncludeVerifiedFlag` (`false` = `Int64`, `true` = `Int64 + Boolean`).
- Run `dotnet test tests/StationeersTradeKit.Tests.csproj -c Release` after any edit (0 warnings, 0 errors).
