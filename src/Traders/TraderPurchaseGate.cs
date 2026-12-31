// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using HarmonyLib;
using Stationeers.ModKit;
using TraderUI;
using Trading;
using UnityEngine;
using LocGameString = Assets.Scripts.Localization2.GameString;

namespace Stationeers.TradeKit;

/// <summary>
/// Declarative purchase-gating rule restricting selected listings at a specific trader
/// behind a custom licence or clearance check.
/// </summary>
public sealed class TraderPurchaseGateRule {
	/// <summary>Target <see cref="TraderData.Id"/> guarded by this rule.</summary>
	public string TraderId { get; set; }

	/// <summary>Localisation key registered for rejected server purchases.</summary>
	public string ErrorLocalizationKey { get; set; }

	/// <summary>User-facing disabled overlay and server rejection label (e.g. <c>SECURITY LICENCE REQUIRED</c>).</summary>
	public string ErrorLabel { get; set; }

	/// <summary>Optional predicate deciding whether a specific item prefab requires clearance (defaults to all listings).</summary>
	public Func<string, bool> RequiresGate { get; set; }

	/// <summary>Predicate checking whether <paramref name="buyer"/> holds the required clearance.</summary>
	public Func<Human, bool> HasClearance { get; set; }

	internal int ErrorHash => Animator.StringToHash(ErrorLocalizationKey ?? string.Empty);
}

/// <summary>
/// Shared Harmony gate for licence-restricted trader listings, driving both the client
/// <see cref="TradeItem"/> disabled overlay and the authoritative server <see cref="TradeDataHelper.BuyItem"/> check.
/// </summary>
public static class TraderPurchaseGate {
	private static readonly List<TraderPurchaseGateRule> Rules = new();
	private static bool _patched;

	/// <summary>
	/// Registers <paramref name="rule"/>, pre-registers its rejection <see cref="LocGameString"/>,
	/// and lazily installs the shared Harmony hooks on <paramref name="harmony"/>.
	/// </summary>
	public static void Register(TraderPurchaseGateRule rule, Harmony harmony, ModLifecycle lifecycle = null) {
		if (rule == null || string.IsNullOrWhiteSpace(rule.TraderId)) {
			return;
		}
		if (!ContainsRule(rule.TraderId, rule.ErrorLocalizationKey)) {
			Rules.Add(rule);
		}
		EnsureLocalization(rule);
		if (harmony != null && !_patched) {
			InstallPatches(harmony);
			lifecycle?.OnShutdown(Shutdown);
		}
	}

	/// <summary>Ensures localisation entries for all registered rules exist on both client and server.</summary>
	public static void EnsureAllLocalizations() {
		for (int i = 0; i < Rules.Count; i++) {
			EnsureLocalization(Rules[i]);
		}
	}

	/// <summary>Clears registered rules on plugin teardown (Harmony unpatching is owned by the mod's Harmony instance).</summary>
	public static void Shutdown() {
		Rules.Clear();
		_patched = false;
	}

	private static bool ContainsRule(string traderId, string errorKey) {
		for (int i = 0; i < Rules.Count; i++) {
			if (string.Equals(Rules[i].TraderId, traderId, StringComparison.Ordinal)
				&& string.Equals(Rules[i].ErrorLocalizationKey, errorKey, StringComparison.Ordinal)) {
				return true;
			}
		}
		return false;
	}

	private static void InstallPatches(Harmony harmony) {
		MethodInfo overlayTarget = AccessTools.Method(typeof(TradeItem), nameof(TradeItem.SetDisabledOverlay));
		MethodInfo overlayPostfix = AccessTools.Method(typeof(TraderPurchaseGate), nameof(TradeItem_SetDisabledOverlay_Postfix));
		if (overlayTarget != null && overlayPostfix != null) {
			harmony.Patch(overlayTarget, postfix: new HarmonyMethod(overlayPostfix));
		}

		MethodInfo buyTarget = AccessTools.Method(
			typeof(TradeDataHelper),
			nameof(TradeDataHelper.BuyItem),
			new[] {
				typeof(SellDataInstance),
				typeof(CreditCard),
				typeof(TraderContact),
				typeof(int),
				typeof(float),
				typeof(LocGameString).MakeByRefType()
			}
		);
		MethodInfo buyPrefix = AccessTools.Method(typeof(TraderPurchaseGate), nameof(TradeDataHelper_BuyItem_Prefix));
		if (buyTarget != null && buyPrefix != null) {
			harmony.Patch(buyTarget, prefix: new HarmonyMethod(buyPrefix));
		}
		_patched = true;
	}

	private static void TradeItem_SetDisabledOverlay_Postfix(TradeItem __instance) {
		if (__instance == null || !__instance._buying || __instance._data == null || __instance._data.NumberAvailable <= 0) {
			return;
		}
		string traderId = TraderCanvas.Instance?._helper?.Contact?.DataInstance?.TraderData?.Id;
		string prefabName = __instance._data.DataInstance?.GetItemPrefab()?.PrefabName;
		TraderPurchaseGateRule blocking = FindBlockingRule(traderId, prefabName, InventoryManager.ParentHuman);
		if (blocking != null) {
			__instance._disabledOverlay?.Show(blocking.ErrorLabel);
		}
	}

	private static bool TradeDataHelper_BuyItem_Prefix(
		SellDataInstance traderIsSelling,
		CreditCard creditCard,
		TraderContact contact,
		ref LocGameString errorMessage,
		ref bool __result
	) {
		string traderId = contact?.DataInstance?.TraderData?.Id;
		string prefabName = traderIsSelling?.GetItemPrefab()?.PrefabName;
		Human buyer = creditCard?.RootParentHuman;
		TraderPurchaseGateRule blocking = FindBlockingRule(traderId, prefabName, buyer);
		if (blocking == null) {
			return true;
		}

		errorMessage = EnsureLocalization(blocking);
		__result = false;
		return false;
	}

	private static TraderPurchaseGateRule FindBlockingRule(string traderId, string prefabName, Human buyer) {
		if (string.IsNullOrEmpty(traderId) || Rules.Count == 0) {
			return null;
		}
		for (int i = 0; i < Rules.Count; i++) {
			TraderPurchaseGateRule rule = Rules[i];
			bool hasClearance = rule.HasClearance != null && rule.HasClearance(buyer);
			if (TraderPurchaseGateEvaluator.ShouldBlockPurchase(rule.TraderId, rule.RequiresGate, traderId, prefabName, hasClearance)) {
				return rule;
			}
		}
		return null;
	}

	private static LocGameString EnsureLocalization(TraderPurchaseGateRule rule) =>
		LocGameString.TryGet(rule.ErrorHash, out LocGameString existing)
			? existing
			: LocGameString.Create(rule.ErrorLocalizationKey, rule.ErrorLabel);
}
