// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Reflection;
using Assets.Scripts.Objects.Electrical;
using Stationeers.ModKit;

namespace Stationeers.TradeKit;

/// <summary>
/// Soft-dependency reflection bridge to <c>DelightfulDiegetics.Api.DiegeticFabricatorApi</c>
/// for triggering clean Verified or glitchy Unverified firmware-upload monitor overlays.
/// </summary>
public static class DiegeticFirmwareUploadBridge {
	private static readonly Type[] UploadParamTypes = {
		typeof(SimpleFabricatorBase),
		typeof(float),
		typeof(string),
		typeof(bool),
		typeof(Action)
	};

	private static readonly SoftApiBridge<MethodInfo> Bridge = new(
		"DelightfulDiegetics.Api.DiegeticFabricatorApi",
		apiType => apiType.GetMethod(
			"TryStartFirmwareUpload",
			BindingFlags.Public | BindingFlags.Static,
			null,
			UploadParamTypes,
			null
		)
	);

	/// <summary>Triggers the diegetic firmware upload overlay if Delightful Diegetics is loaded.</summary>
	public static bool TryTrigger(
		SimpleFabricatorBase fabricator,
		float durationSeconds,
		string title,
		bool verified,
		Action onCompleted,
		Action<string> logWarning = null
	) {
		if (!Bridge.TryGet(out MethodInfo method)) {
			return false;
		}
		object result = SoftModCompat.TryInvokeStatic(
			method,
			new object[] { fabricator, durationSeconds, title, verified, onCompleted },
			logWarning
		);
		return result is bool ok && ok;
	}

	/// <summary>Disposes the assembly probe on plugin shutdown.</summary>
	public static void Shutdown() => Bridge.Dispose();
}
