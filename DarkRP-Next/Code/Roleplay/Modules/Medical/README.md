# Medical (Hospital and EMS)

Business-Plan section 3. Owner: Medical role. Settings and play rules: [Docs/Configuration/Medical.md](../../../../Docs/Configuration/Medical.md).

## Files
- `Shared/DrnMedical.cs`: enums (`DrnMedicalService`, `DrnMedicalRefusal`, `DrnMedicalAction`, `DrnEmsCallState`), the client records, `DrnMedicalRules` (pure), `DrnMedicalText` (English), `DrnMedicalWire`, and `MedicalBook` (patients, calls, offers; pure, offline-testable).
- `Shared/GameManager.Medical.cs`: the client API below, `rp_*` commands, RPCs.
- `Client/DrnTreatmentScreen.razor` (+ `DrnTreatmentOverlay`, `DrnMedicalMount`): the NPC doctor's treatment screen, a Theme sheet opened on `MedicalTreatmentOpened`.
- `Shared/GameManager.Medical.Flow.cs`: the host flow (requests, death hold, revive spawn, NPC doctor and crew, pushes). Runs on the dedicated host and in the editor dev session.
- `Shared/MedicalBackend.cs`: `IMedicalBackend` + `MedicalTuning`. `Server/MedicalBackend.Server.cs` answers through `Businesses`; `Shared/GameManager.Medical.Dev.cs` answers in memory (`rp_dev_medical`).
- `Shared/DrnMedicalSystem.cs`: routes Sandbox's OnDied, OnPlayerRespawning, OnPlayerSpawned and the frame tick.
- `Shared/DrnMedicalNpcUse.cs`: Use on the NPC doctor.
- `Configuration/MedicalPolicy.Server.cs`: `darkrp/medical.json`.

## Client API (GameManager, client side)
State pushed by the host whenever it changes:
- `LocalDowned` (`DrnDownedState?`) + `MedicalDownedChanged`: the death screen. `HoldUntilUnix` (respawn waits until then), `WindowEndsUnix`, `Called`, `CallState`, `ResponderName`, `NpcEtaUnix`, `CallFee`, `CanCall`.
- `LocalEmsCalls` (`IReadOnlyList<DrnEmsCall>`) + `EmsCallsChanged`: on-duty paramedics only. Directions: `DrnMedicalRules.Directions( me.x, me.y, me.z, call.X, call.Y, call.Z )` ("240 m north-east"). No world markers.
- `LocalMedicalOffer` (`DrnMedicalOffer?`) + `MedicalOfferChanged`: care offered to the local player.
- `MedicalTreatmentOpened` (`DrnTreatmentSnapshot`): the host accepted Use on the NPC doctor; open the treatment screen.
- `MedicalResultReply( request, action, refusal, text )`: every request's answer; `text` is ready to show.

Requests (each answered by `MedicalResultReply` with the same request id):
- Death screen: `RequestEmsCall`, `RequestEmsCancel`, `RequestMedicalGiveUp` (respawn now).
- Menu (alive): `RequestEmsCall( request )` calls EMS for the nearest downed player within `WitnessCallRange` (or pass `patient`, a SteamID64).
- Treatment screen: `RequestNpcTreatment( npc, DrnMedicalService.Heal|Treat, request )`.
- Offer prompt: `RequestMedicalOfferAnswer( offer.Id, accept, request )`.
- Staff: `RequestMedicalOffer( service, patientSteamId or 0, request )`; the staff member gets a second reply (Accept or Decline) when the patient answers.
- EMS calls tab: `RequestEmsCalls`, `RequestEmsAccept( call.Id, request )`, `RequestEmsRevive( call.Id, request )`.

Fees and their bounds are Business services (`Businesses.Fee`, Business page Services tab); Medical charges them through `Businesses.PayService`.
