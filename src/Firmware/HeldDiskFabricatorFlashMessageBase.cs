// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Entities;
using Stationeers.ModKit.Networking;

namespace Stationeers.TradeKit;

/// <summary>
/// <see cref="FabricatorFlashMessageBase{TFabricator}"/> specialisation that validates the
/// requesting multiplayer client is alive, within reach, holding the required firmware disk prefab,
/// and permitted by any extra server policy (such as handcuffs or MkII device locks).
/// </summary>
public abstract class HeldDiskFabricatorFlashMessageBase<TFabricator> : FabricatorFlashMessageBase<TFabricator>
	where TFabricator : SimpleFabricatorBase {
	/// <summary>Maximum distance (metres) from the fabricator permitted for a flash request.</summary>
	protected virtual float MaxRangeMeters => 5f;

	/// <summary>Parameterless constructor required by LaunchPadBooster deserialisation.</summary>
	protected HeldDiskFabricatorFlashMessageBase() { }

	/// <summary>Creates a flash sync message for <paramref name="fabricatorId"/>.</summary>
	protected HeldDiskFabricatorFlashMessageBase(long fabricatorId, bool verified = false)
		: base(fabricatorId, verified) { }

	/// <summary>Returns the prefab name of the firmware disk the sender must be holding.</summary>
	protected abstract string GetRequiredDiskPrefab(bool verified);

	/// <summary>Optional extra server-side permission check (e.g. handcuffs or MkII device lock).</summary>
	protected virtual bool CanServerFlash(TFabricator fabricator, Human sender) => true;

	/// <inheritdoc />
	protected override bool ValidateServerFlash(long clientId, TFabricator fabricator) {
		string diskPrefab = GetRequiredDiskPrefab(Verified);
		if (!HeldItemValidation.TryValidateSenderInRange(clientId, fabricator.Position, MaxRangeMeters, out Human sender)) {
			return false;
		}
		if (!HeldItemValidation.IsHoldingPrefab(sender, diskPrefab)) {
			return false;
		}
		return CanServerFlash(fabricator, sender);
	}
}
