// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Networking;
using Assets.Scripts.Objects.Electrical;
using LaunchPadBooster.Networking;
using Stationeers.ModKit;

namespace Stationeers.TradeKit;

/// <summary>
/// Shared <see cref="INetworkMessage"/> base for firmware flash synchronisation on a
/// <see cref="SimpleFabricatorBase"/>, preserving optional <see cref="Verified"/> wire framing,
/// client pending-unlock recording, and server-side power + validation gating.
/// </summary>
public abstract class FabricatorFlashMessageBase<TFabricator> : INetworkMessage
	where TFabricator : SimpleFabricatorBase {
	/// <summary>Reference ID of the target fabricator.</summary>
	public long FabricatorId { get; set; }

	/// <summary>Optional verified-firmware flag serialised when <see cref="IncludeVerifiedFlag"/> is <c>true</c>.</summary>
	public bool Verified { get; set; }

	/// <summary>When <c>true</c>, writes and reads <see cref="Verified"/> after <see cref="FabricatorId"/>.</summary>
	protected virtual bool IncludeVerifiedFlag => false;

	/// <summary>Whether this firmware subsystem is currently enabled.</summary>
	protected virtual bool IsFeatureEnabled => true;

	/// <summary>When <c>true</c>, the server rejects flash requests if the fabricator is unpowered or switched off.</summary>
	protected virtual bool RequirePowerOn => true;

	/// <summary>Parameterless constructor required by LaunchPadBooster deserialisation.</summary>
	protected FabricatorFlashMessageBase() { }

	/// <summary>Creates a flash sync message for <paramref name="fabricatorId"/>.</summary>
	protected FabricatorFlashMessageBase(long fabricatorId, bool verified = false) {
		FabricatorId = fabricatorId;
		Verified = verified;
	}

	/// <inheritdoc />
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteInt64(FabricatorId);
		if (IncludeVerifiedFlag) {
			writer.WriteBoolean(Verified);
		}
	}

	/// <inheritdoc />
	public void Deserialize(RocketBinaryReader reader) {
		FabricatorId = reader.ReadInt64();
		if (IncludeVerifiedFlag) {
			Verified = reader.ReadBoolean();
		}
	}

	/// <inheritdoc />
	public void Process(long clientId) {
		if (!IsFeatureEnabled || FabricatorId <= 0L) {
			return;
		}

		if (!ThingLifetime.TryFindAlive(FabricatorId, out TFabricator fabricator)) {
			if (!NetworkManager.IsServer) {
				OnPendingUnlock(FabricatorId);
			}
			return;
		}

		if (NetworkManager.IsServer) {
			if (RequirePowerOn && (!fabricator.Powered || !fabricator.OnOff)) {
				return;
			}
			if (!ValidateServerFlash(clientId, fabricator)) {
				return;
			}
			OnStartFlash(fabricator, Verified, broadcast: true);
			return;
		}

		OnStartFlash(fabricator, Verified, broadcast: false);
	}

	/// <summary>Validates server-side authority, distance, held disk, and optional device locks.</summary>
	protected virtual bool ValidateServerFlash(long clientId, TFabricator fabricator) => true;

	/// <summary>Records an unlock received on a client before <paramref name="fabricatorId"/> spawned.</summary>
	protected abstract void OnPendingUnlock(long fabricatorId);

	/// <summary>Starts the firmware flash sequence on <paramref name="fabricator"/>.</summary>
	protected abstract void OnStartFlash(TFabricator fabricator, bool verified, bool broadcast);
}
