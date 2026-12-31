// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;

namespace Stationeers.TradeKit;

/// <summary>
/// Pure rule evaluation helper for <see cref="TraderPurchaseGate"/> matching trader IDs and
/// item prefab predicates without Unity or Harmony dependencies.
/// </summary>
public static class TraderPurchaseGateEvaluator {
	/// <summary>
	/// Returns <c>true</c> when a purchase of <paramref name="prefabName"/> from <paramref name="traderId"/>
	/// matches <paramref name="ruleTraderId"/> + <paramref name="requiresGate"/> and <paramref name="hasClearance"/> is <c>false</c>.
	/// </summary>
	public static bool ShouldBlockPurchase(
		string ruleTraderId,
		Func<string, bool> requiresGate,
		string traderId,
		string prefabName,
		bool hasClearance
	) {
		if (string.IsNullOrEmpty(ruleTraderId)
			|| !string.Equals(traderId, ruleTraderId, StringComparison.Ordinal)) {
			return false;
		}
		if (requiresGate != null && !requiresGate(prefabName)) {
			return false;
		}
		return !hasClearance;
	}
}
