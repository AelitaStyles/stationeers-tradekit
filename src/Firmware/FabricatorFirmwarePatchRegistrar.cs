// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Reflection;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using HarmonyLib;
using Stationeers.ModKit;

namespace Stationeers.TradeKit;

/// <summary>
/// Resolves whether a held item <paramref name="disk"/> can flash a fabricator, producing the
/// action prompt label and verified-firmware flag.
/// </summary>
public delegate bool FirmwareDiskMatchDelegate(DynamicThing disk, out string actionMessage, out bool verified);

internal interface IFabricatorFirmwareBinding {
	Type FabricatorType { get; }
	void OnRefreshDynamicThings(SimpleFabricatorBase fabricator);
	bool TryHandleAttack(Thing target, DynamicThing sourceItem, bool doAction, ref Thing.DelayedActionInstance result);
	void OnInitialiseSaveData(Thing thing, ThingSaveData savedData);
	void OnDeserializeSave(Thing thing, ThingSaveData saveData);
	void OnFinishedLoad(SimpleFabricatorBase fabricator);
	void OnDestroy(Thing thing);
}

/// <summary>
/// Declarative firmware-gating binding for a concrete <see cref="SimpleFabricatorBase"/> subclass.
/// </summary>
public sealed class FabricatorFirmwarePatchBinding<TFabricator> : IFabricatorFirmwareBinding
	where TFabricator : SimpleFabricatorBase {
	/// <summary>Optional dynamic predicate gating whether this binding is active (defaults to <c>true</c>).</summary>
	public Func<bool> IsActive { get; set; }

	/// <summary>Per-fabricator firmware unlock and flash tracker.</summary>
	public FabricatorFirmwareTracker<TFabricator> Tracker { get; set; }

	/// <summary>Returns the mutable valid recipe list on a fabricator instance (e.g. <c>f =&gt; f._validDynamicThings</c>).</summary>
	public Func<TFabricator, List<DynamicThing>> GetValidRecipes { get; set; }

	/// <summary>Predicate matching recipes that should remain hidden while locked.</summary>
	public Func<DynamicThing, bool> IsGatedRecipe { get; set; }

	/// <summary>Matches held firmware disk items to an interaction label and verified flag.</summary>
	public FirmwareDiskMatchDelegate TryMatchDisk { get; set; }

	/// <summary>Prompt shown when the fabricator is switched off or unpowered.</summary>
	public string PowerPrompt { get; set; } = "Power on fabricator";

	/// <summary>Optional authorisation check evaluated before flashing (e.g. MkII device locks).</summary>
	public Func<TFabricator, DynamicThing, bool> IsAuthorised { get; set; }

	/// <summary>Callback invoked when the player completes the flash interaction.</summary>
	public Action<TFabricator, bool> OnRequestFlash { get; set; }

	Type IFabricatorFirmwareBinding.FabricatorType => typeof(TFabricator);

	private bool IsCurrentlyActive => IsActive == null || IsActive();

	void IFabricatorFirmwareBinding.OnRefreshDynamicThings(SimpleFabricatorBase fabricator) {
		if (!IsCurrentlyActive || Tracker == null || GetValidRecipes == null || fabricator is not TFabricator typed) {
			return;
		}
		if (!Tracker.IsUnlocked(typed.ReferenceId)) {
			FabricatorFirmwareHelper.FilterRecipes(GetValidRecipes(typed), IsGatedRecipe);
		}
	}

	bool IFabricatorFirmwareBinding.TryHandleAttack(
		Thing target,
		DynamicThing sourceItem,
		bool doAction,
		ref Thing.DelayedActionInstance result
	) {
		if (!IsCurrentlyActive || Tracker == null || TryMatchDisk == null || target is not TFabricator typed) {
			return false;
		}
		if (!TryMatchDisk(sourceItem, out string actionMessage, out bool verified)) {
			return false;
		}

		result = FabricatorFirmwareHelper.BuildFlashAction(
			typed,
			actionMessage,
			PowerPrompt,
			Tracker.IsUnlocked(typed.ReferenceId),
			Tracker.IsFlashing(typed.ReferenceId),
			doAction,
			() => OnRequestFlash?.Invoke(typed, verified),
			isAuthorised: IsAuthorised != null ? () => IsAuthorised(typed, sourceItem) : null
		);
		return true;
	}

	void IFabricatorFirmwareBinding.OnInitialiseSaveData(Thing thing, ThingSaveData savedData) {
		if (IsCurrentlyActive && Tracker != null && thing is TFabricator typed) {
			Tracker.WriteToSaveData(typed, savedData);
		}
	}

	void IFabricatorFirmwareBinding.OnDeserializeSave(Thing thing, ThingSaveData saveData) {
		if (IsCurrentlyActive && Tracker != null && thing is TFabricator typed) {
			Tracker.ReadFromSaveData(typed, saveData);
		}
	}

	void IFabricatorFirmwareBinding.OnFinishedLoad(SimpleFabricatorBase fabricator) {
		if (IsCurrentlyActive && Tracker != null && fabricator is TFabricator typed) {
			Tracker.ApplyRestoredUnlock(typed);
		}
	}

	void IFabricatorFirmwareBinding.OnDestroy(Thing thing) {
		if (IsCurrentlyActive && Tracker != null && thing is TFabricator typed) {
			Tracker.Remove(typed.ReferenceId);
		}
	}
}

/// <summary>
/// Shared Harmony patch registrar for firmware-gated fabricators, installing shared <see cref="Thing"/>
/// and <see cref="SimpleFabricatorBase"/> hooks once per mod and per-subclass <c>RefreshDynamicThings</c> hooks.
/// </summary>
public static class FabricatorFirmwarePatchRegistrar {
	private static readonly List<IFabricatorFirmwareBinding> Bindings = new();
	private static readonly HashSet<Type> PatchedFabricatorTypes = new();
	private static bool _sharedPatchesInstalled;

	/// <summary>Registers <paramref name="binding"/> and installs any required Harmony hooks on <paramref name="harmony"/>.</summary>
	public static void Register<TFabricator>(
		FabricatorFirmwarePatchBinding<TFabricator> binding,
		Harmony harmony,
		ModLifecycle lifecycle = null
	) where TFabricator : SimpleFabricatorBase {
		if (binding == null) {
			return;
		}
		Bindings.Add(binding);

		if (harmony == null) {
			return;
		}
		if (!_sharedPatchesInstalled) {
			InstallSharedPatches(harmony);
			lifecycle?.OnShutdown(Shutdown);
		}
		EnsureRefreshPatch(harmony, typeof(TFabricator));
	}

	/// <summary>Clears registered bindings on plugin teardown (Harmony unpatching is owned by the mod's Harmony instance).</summary>
	public static void Shutdown() {
		Bindings.Clear();
		PatchedFabricatorTypes.Clear();
		_sharedPatchesInstalled = false;
	}

	private static void InstallSharedPatches(Harmony harmony) {
		PatchMethod(harmony, typeof(Thing), nameof(Thing.AttackWith), nameof(Thing_AttackWith_Prefix), isPrefix: true);
		PatchMethod(harmony, typeof(Thing), nameof(Thing.InitialiseSaveData), nameof(Thing_InitialiseSaveData_Postfix), isPrefix: false);
		PatchMethod(harmony, typeof(Thing), nameof(Thing.DeserializeSave), nameof(Thing_DeserializeSave_Postfix), isPrefix: false);
		PatchMethod(harmony, typeof(SimpleFabricatorBase), nameof(SimpleFabricatorBase.OnFinishedLoad), nameof(SimpleFabricatorBase_OnFinishedLoad_Postfix), isPrefix: false);
		PatchMethod(harmony, typeof(Thing), nameof(Thing.OnDestroy), nameof(Thing_OnDestroy_Prefix), isPrefix: true);
		_sharedPatchesInstalled = true;
	}

	private static void EnsureRefreshPatch(Harmony harmony, Type fabricatorType) {
		if (!PatchedFabricatorTypes.Add(fabricatorType)) {
			return;
		}
		PatchMethod(harmony, fabricatorType, nameof(SimpleFabricatorBase.RefreshDynamicThings), nameof(Fabricator_RefreshDynamicThings_Postfix), isPrefix: false);
	}

	private static void PatchMethod(Harmony harmony, Type targetType, string methodName, string hookName, bool isPrefix) {
		MethodInfo target = AccessTools.Method(targetType, methodName);
		MethodInfo hook = AccessTools.Method(typeof(FabricatorFirmwarePatchRegistrar), hookName);
		if (target == null || hook == null) {
			return;
		}
		if (isPrefix) {
			harmony.Patch(target, prefix: new HarmonyMethod(hook));
		} else {
			harmony.Patch(target, postfix: new HarmonyMethod(hook));
		}
	}

	private static void Fabricator_RefreshDynamicThings_Postfix(SimpleFabricatorBase __instance) {
		if (__instance == null) {
			return;
		}
		for (int i = 0; i < Bindings.Count; i++) {
			Bindings[i].OnRefreshDynamicThings(__instance);
		}
	}

	private static bool Thing_AttackWith_Prefix(
		Thing __instance,
		Attack attack,
		bool doAction,
		ref Thing.DelayedActionInstance __result
	) {
		DynamicThing source = attack.SourceItem;
		if (__instance == null || source == null) {
			return true;
		}
		for (int i = 0; i < Bindings.Count; i++) {
			if (Bindings[i].TryHandleAttack(__instance, source, doAction, ref __result)) {
				return false;
			}
		}
		return true;
	}

	private static void Thing_InitialiseSaveData_Postfix(Thing __instance, ref ThingSaveData savedData) {
		if (__instance == null || savedData == null) {
			return;
		}
		for (int i = 0; i < Bindings.Count; i++) {
			Bindings[i].OnInitialiseSaveData(__instance, savedData);
		}
	}

	private static void Thing_DeserializeSave_Postfix(Thing __instance, ThingSaveData saveData) {
		if (__instance == null || saveData == null) {
			return;
		}
		for (int i = 0; i < Bindings.Count; i++) {
			Bindings[i].OnDeserializeSave(__instance, saveData);
		}
	}

	private static void SimpleFabricatorBase_OnFinishedLoad_Postfix(SimpleFabricatorBase __instance) {
		if (__instance == null) {
			return;
		}
		for (int i = 0; i < Bindings.Count; i++) {
			Bindings[i].OnFinishedLoad(__instance);
		}
	}

	private static void Thing_OnDestroy_Prefix(Thing __instance) {
		if (__instance == null) {
			return;
		}
		for (int i = 0; i < Bindings.Count; i++) {
			Bindings[i].OnDestroy(__instance);
		}
	}
}
