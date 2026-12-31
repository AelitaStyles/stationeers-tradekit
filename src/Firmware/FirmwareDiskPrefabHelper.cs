// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using Stationeers.PrefabKit;
using UnityEngine;

namespace Stationeers.TradeKit;

/// <summary>
/// Helper for cloning vanilla <c>ItemDataDisk</c> into tinted or custom-mesh firmware floppy prefabs.
/// </summary>
public static class FirmwareDiskPrefabHelper {
	private static readonly Vector3 ThumbnailViewDir = new(0.35f, 0.32f, -0.88f);
	private const float ThumbnailRollDeg = 72f;

	/// <summary>Clones <paramref name="source"/> into a tinted, non-craftable firmware disk prefab if not already present.</summary>
	public static DataDisk RegisterDisk(
		DataDisk source,
		string prefabName,
		string displayName,
		string description,
		ColorType swatch
	) => RegisterDisk(
		source,
		prefabName,
		displayName,
		description,
		configure: disk => PrefabSwatchHelper.ApplySwatch(disk, swatch, setInteractColor: true),
		craftable: false
	);

	/// <summary>
	/// Clones <paramref name="source"/> into a registered firmware disk prefab with custom configuration
	/// (such as swatch tinting or custom mesh swapping) and optional craftable registration.
	/// </summary>
	public static DataDisk RegisterDisk(
		DataDisk source,
		string prefabName,
		string displayName,
		string description,
		Action<DataDisk> configure,
		bool craftable = false
	) {
		if (source == null || Prefab.Find<DataDisk>(prefabName) != null) {
			return null;
		}

		DataDisk clone = PrefabCloneHelper.CloneDormant<DataDisk>(
			source,
			prefabName,
			disk => {
				PrefabLocalization.RegisterThing(disk.PrefabHash, displayName, description);
				configure?.Invoke(disk);
			}
		);
		if (clone == null) {
			return null;
		}

		Sprite thumb = null;
		if (!PrefabRegistryHelper.IsHeadless) {
			thumb = PrefabThumbnailRenderer.AssignRenderedThumbnail(
				clone,
				viewDir: ThumbnailViewDir,
				cameraRollDeg: ThumbnailRollDeg,
				fallbackSource: source
			);
		}
		if (craftable) {
			PrefabRegistryHelper.RegisterCraftableDynamicThing(clone, MachineTier.TierOne, thumb);
		} else {
			PrefabRegistryHelper.RegisterDynamicThing(clone);
		}
		return clone;
	}
}
