// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Diagnostics;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Xunit;

namespace Stationeers.TradeKit.Tests;

public sealed class TradeKitTests : IDisposable {
	public void Dispose() {
		GameManager.IsBatchMode = false;
		GameManager.RunSimulation = true;
		NetworkManager.IsClient = false;
		NetworkManager.IsServer = false;
	}

	[Fact]
	public void TraderPurchaseGateEvaluator_BlocksOnlyMatchingTraderAndUnlicensedPrefabs() {
		static bool RequiresSecurityLicence(string prefab) => prefab != "ItemSecurityLicense";

		Assert.True(TraderPurchaseGateEvaluator.ShouldBlockPurchase(
			"FrontierSecurity", RequiresSecurityLicence, "FrontierSecurity", "ItemSecurityPistol", hasClearance: false));
		Assert.False(TraderPurchaseGateEvaluator.ShouldBlockPurchase(
			"FrontierSecurity", RequiresSecurityLicence, "FrontierSecurity", "ItemSecurityPistol", hasClearance: true));
		Assert.False(TraderPurchaseGateEvaluator.ShouldBlockPurchase(
			"FrontierSecurity", RequiresSecurityLicence, "FrontierSecurity", "ItemSecurityLicense", hasClearance: false));
		Assert.False(TraderPurchaseGateEvaluator.ShouldBlockPurchase(
			"FrontierSecurity", RequiresSecurityLicence, "OtherTrader", "ItemSecurityPistol", hasClearance: false));
	}

	[Fact]
	public void FabricatorTracker_SanitisesDurationsAndEnforcesDeadlines() {
		Assert.Equal(0f, FabricatorFirmwareTracker<SimpleFabricatorBase>.SanitiseDuration(-5f));
		Assert.Equal(0f, FabricatorFirmwareTracker<SimpleFabricatorBase>.SanitiseDuration(float.NaN));
		Assert.Equal(0f, FabricatorFirmwareTracker<SimpleFabricatorBase>.SanitiseDuration(float.PositiveInfinity));
		Assert.Equal(3600f, FabricatorFirmwareTracker<SimpleFabricatorBase>.SanitiseDuration(999999f));
		Assert.Equal(4.5f, FabricatorFirmwareTracker<SimpleFabricatorBase>.SanitiseDuration(4.5f));

		long start = 1_000_000L;
		long deadline = FabricatorFirmwareTracker<SimpleFabricatorBase>.ComputeDeadlineTicks(start, 4f);
		Assert.True(deadline > start);
	}

	[Fact]
	public void FabricatorTracker_StartFlashHandlesActiveCoroutineExpiryAndSelfHeal() {
		GameManager.IsBatchMode = true;
		var tracker = new FabricatorFirmwareTracker<SimpleFabricatorBase>("TestFw");
		var fab = new SimpleFabricatorBase { ReferenceId = 9001L, isActiveAndEnabled = true };
		Thing.Register(9001L, fab);

		try {
			int broadcastCount = 0;
			int unlockCount = 0;
			tracker.StartFlash(fab, 5f, "FIRMWARE", verified: true, () => broadcastCount++, _ => unlockCount++);

			Assert.Equal(1, broadcastCount);
			Assert.True(tracker.IsFlashing(9001L));
			Assert.False(tracker.IsUnlocked(9001L));
			Assert.NotNull(fab.LastCoroutine);

			tracker.StartFlash(fab, 5f, "FIRMWARE", verified: true, () => broadcastCount++, _ => unlockCount++);
			Assert.Equal(1, broadcastCount);

			long farFuture = Stopwatch.GetTimestamp() + (long)(30.0 * Stopwatch.Frequency);
			Assert.False(tracker.IsFlashingAtTick(9001L, farFuture));
			Assert.False(tracker.IsFlashing(9001L));

			Assert.True(fab.LastCoroutine.MoveNext());
			Assert.IsType<UnityEngine.WaitForSecondsRealtime>(fab.LastCoroutine.Current);
			Assert.False(fab.LastCoroutine.MoveNext());
			Assert.True(tracker.IsUnlocked(9001L));
			Assert.Equal(1, unlockCount);
			Assert.True(fab.NeedsValidate);
			Assert.Equal(1, fab.RefreshCount);
		} finally {
			Thing.Unregister(9001L);
		}
	}

	[Fact]
	public void FabricatorTracker_CoroutineRejectionAndDeactivationSelfHealCleanly() {
		GameManager.IsBatchMode = true;
		var tracker = new FabricatorFirmwareTracker<SimpleFabricatorBase>("TestFw");
		var fab = new SimpleFabricatorBase {
			ReferenceId = 9002L,
			isActiveAndEnabled = true,
			ThrowOnStartCoroutine = true
		};
		Thing.Register(9002L, fab);

		try {
			int unlocked = 0;
			tracker.StartFlash(fab, 5f, "FIRMWARE", verified: false, onUnlocked: _ => unlocked++);
			Assert.False(tracker.IsFlashing(9002L));
			Assert.True(tracker.IsUnlocked(9002L));
			Assert.Equal(1, unlocked);

			tracker.Remove(9002L);
			Assert.False(tracker.IsUnlocked(9002L));
		} finally {
			Thing.Unregister(9002L);
		}
	}

	[Fact]
	public void FabricatorFirmwareHelper_FiltersRecipesAndBuildsFlashActions() {
		DynamicThing keep = new() { Tag = "Keep" };
		DynamicThing gated = new() { Tag = "Gated" };
		List<DynamicThing> list = new() { keep, gated, keep };

		FabricatorFirmwareHelper.FilterRecipes(list, item => item.Tag == "Gated");
		Assert.Equal(2, list.Count);
		Assert.All(list, item => Assert.Equal("Keep", item.Tag));

		SimpleFabricatorBase fab = new() { Powered = false, OnOff = true };
		bool executed = false;

		Assert.True(FabricatorFirmwareHelper.BuildFlashAction(fab, "Flash", "Power on", false, false, true, () => executed = true).Failed);
		Assert.False(executed);

		fab.Powered = true;
		Assert.True(FabricatorFirmwareHelper.BuildFlashAction(fab, "Flash", "Power on", false, false, true, () => executed = true, isAuthorised: () => false).Failed);
		Assert.False(executed);

		Assert.False(FabricatorFirmwareHelper.BuildFlashAction(fab, "Flash", "Power on", false, false, true, () => executed = true, isAuthorised: () => true).Failed);
		Assert.True(executed);
	}

	[Fact]
	public void FabricatorFlashMessageBase_RoundTripsWireFormatAndEnforcesServerRules() {
		var writer = new RocketBinaryWriter();
		var outgoing = new TestFlashMessage(4242L, verified: true, includeVerified: true);
		outgoing.Serialize(writer);

		var incoming = new TestFlashMessage(0L, verified: false, includeVerified: true);
		incoming.Deserialize(new RocketBinaryReader(writer.ToArray()));
		Assert.Equal(4242L, incoming.FabricatorId);
		Assert.True(incoming.Verified);

		// Client records pending unlock when fabricator has not spawned yet.
		NetworkManager.IsServer = false;
		incoming.Process(1L);
		Assert.Equal(4242L, incoming.LastPendingId);
		Assert.Equal(0, incoming.FlashCalls);

		// Server rejects unpowered fabricator and allows powered + validated fabricator.
		var fab = new SimpleFabricatorBase { ReferenceId = 4242L, Powered = false, OnOff = true, isActiveAndEnabled = true };
		Thing.Register(4242L, fab);
		try {
			NetworkManager.IsServer = true;
			incoming.AllowServer = true;
			incoming.Process(1L);
			Assert.Equal(0, incoming.FlashCalls);

			fab.Powered = true;
			incoming.AllowServer = false;
			incoming.Process(1L);
			Assert.Equal(0, incoming.FlashCalls);

			incoming.AllowServer = true;
			incoming.Process(1L);
			Assert.Equal(1, incoming.FlashCalls);
			Assert.True(incoming.LastBroadcast);
		} finally {
			Thing.Unregister(4242L);
		}
	}

	private sealed class TestFlashMessage : FabricatorFlashMessageBase<SimpleFabricatorBase> {
		private readonly bool _includeVerified;
		public bool AllowServer { get; set; } = true;
		public long LastPendingId { get; private set; }
		public int FlashCalls { get; private set; }
		public bool LastBroadcast { get; private set; }

		public TestFlashMessage(long id, bool verified, bool includeVerified) : base(id, verified) {
			_includeVerified = includeVerified;
		}

		protected override bool IncludeVerifiedFlag => _includeVerified;
		protected override bool ValidateServerFlash(long clientId, SimpleFabricatorBase fabricator) => AllowServer;
		protected override void OnPendingUnlock(long fabricatorId) => LastPendingId = fabricatorId;
		protected override void OnStartFlash(SimpleFabricatorBase fabricator, bool verified, bool broadcast) {
			FlashCalls++;
			LastBroadcast = broadcast;
		}
	}
}
