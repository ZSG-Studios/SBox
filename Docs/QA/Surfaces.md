# Presentation inventory

QA owns this file (Status U1-10, U5-06, U1-22). It lists every Razor file in the repository, at commit a927f36d, with:

- its owner role;
- its disposition;
- the UI-Matrix row that decides whether it is seen.

There are 197 Razor files at a927f36d: 76 inherited from Sandbox and 121 in `Code/Roleplay`. HUD deleted `DrnAim` since (bd00df81), so 120 remain. Codex `surfaces.json` (Integration 212 and 215) was only a reference. This list comes from `git ls-files "*.razor"`, `SandboxUiChecks` and `Docs/QA/UI-Matrix.md`.

**Codex evidence is history only (U6-01).** The Codex integration checkpoints (revisions 212–259 and their `../work/` links in UI-Plan) live outside this repository and are kept only as history. Current proof comes from `ServerTests/` (offline suites), `Docs/QA/UI-Matrix.md` (seen screens), `Docs/QA/LocalRun-Checklist.md` (real keys and second players) and `Docs/Team/evidence/` (shots).

**Keeping it current.** A new Razor file needs a row here in the same commit as its first UI-Matrix row. A deleted one moves to "Deleted" with its commit. QA re-counts on each Release Audit pass with:

```
git ls-files "*.razor" | wc -l
git ls-files "Code/Roleplay/*.razor" | wc -l
```

## Dispositions

| Disposition | Meaning | Enforced by |
|---|---|---|
| **DRN screen** | A DarkRP Next screen or HUD element a player sees | its UI-Matrix row |
| **DRN part** | A piece of a DRN screen (tab, card, sheet), seen through that screen's row | the parent's UI-Matrix row |
| **Theme component** | A shared building block, with no player flow of its own | every screen that uses it; Theme's gallery shots |
| **Vetoed** | Inherited Sandbox UI that DarkRP Next replaced: never mounted, created, opened or restored | `SandboxUiChecks` (Configuration suite): the `InheritedUi` list fails any create or open call in `Code/Roleplay`, and the scene check fails any mounted non-DRN type outside `AllowedSceneTypes`; LocalRun rows 7–12 for the rendered result |
| **Kept invisible** | Inherited container that DarkRP Next's own UI lives in; its stock content never draws (as with ContextMenuHost, U3-28) | `AllowedSceneTypes`, plus the `DrnSpawnHide.scss` pin in `SandboxUiChecks` |
| **Unreachable** | Inherited UI that only a vetoed or hidden parent, or a tool outside `DrnToolPolicy`, opens | transitively by its parent's veto or hide; no separate check |
| **Dev only** | Editor or developer tool, not reachable by a player in a real session | the owner's suite where named |
| **Not mounted** | DarkRP Next file with no mount point found at this commit | flagged to its owner below |

## Inherited Sandbox (76 files, owner Sandbox Core, unedited)

Replacement owners are named where a DarkRP Next screen took the place.

| File (under `Code/`) | Disposition | Replaced by (owner) | UI-Matrix / LocalRun |
|---|---|---|---|
| `PhotoMode/PhotoModeOverlay.razor` | Vetoed (`DrnPhotoModeBlock` clears the press) | none (HUD) | LocalRun 7 |
| `UI/Components/CloudSpawnList.razor` | Unreachable (stock Q menu) | Q menu (UI Spawn) | Q menu |
| `UI/Components/PanelSwitcher.razor` | Unreachable (stock Q menu) | Q menu (UI Spawn) | Q menu |
| `UI/Components/SpawnMenuContent.razor` | Unreachable (stock Q menu) | Q menu (UI Spawn) | Q menu |
| `UI/Components/SpawnMenuEmptyState.razor` | Unreachable (stock Q menu) | Q menu (UI Spawn) | Q menu |
| `UI/Components/SpawnMenuFilter.razor` | Unreachable (stock Q menu) | Q menu (UI Spawn) | Q menu |
| `UI/Components/SpawnMenuPage.razor` | Unreachable (stock Q menu) | Q menu (UI Spawn) | Q menu |
| `UI/Components/SpawnMenuPath.razor` | Unreachable (stock Q menu) | Q menu (UI Spawn) | Q menu |
| `UI/Components/SpawnMenuToolbar.razor` | Unreachable (stock Q menu) | Q menu (UI Spawn) | Q menu |
| `UI/Components/WorkshopBrowser.razor` | Unreachable (stock Dupes and Saves pages) | Q menu · Dupes (UI Spawn) | Q menu · Dupes |
| `UI/Components/WorkshopGrid.razor` | Unreachable (stock Q menu) | Q menu (UI Spawn) | Q menu |
| `UI/Components/WorkshopIcon.razor` | Unreachable (stock Q menu) | Q menu (UI Spawn) | Q menu |
| `UI/Components/WorkshopToolbar.razor` | Unreachable (stock Q menu) | Q menu (UI Spawn) | Q menu |
| `UI/ContextMenu/ContextMenuHost.razor` | Kept invisible (U3-28: tools slot and settings bar hidden; `DrnSpawnRouter` attaches our C card) | C card (UI Tools) | C card; LocalRun 11 |
| `UI/ContextMenu/GameObjectInspector.razor` | Unreachable (stock Tools tab, hidden) | C card (UI Tools) | C card; LocalRun 11 |
| `UI/ContextMenu/Inspector.razor` | Unreachable (inside ContextMenuHost; `DrnSpawnRouter.CloseSandboxPopups`) | C card (UI Tools) | C card; LocalRun 11 |
| `UI/Controls/GameResourceControl.razor` | Unreachable (stock tool and inspector property editor) | tool sheet (UI Tools) | Q menu · Tools tab |
| `UI/Controls/ResourcePickerButton.razor` | Unreachable (stock inspector) | tool sheet (UI Tools) | Q menu · Tools tab |
| `UI/Controls/ResourceSelectControl.razor` | Unreachable (stock tool property editor) | tool sheet (UI Tools) | Q menu · Tools tab |
| `UI/Controls/ResourceSelectPopup.razor` | Vetoed (pinned: never named in `Client/Interface/Spawn`) | `DrnToolSheetMaterials` (UI Tools) | Q menu · Tools tab |
| `UI/Controls/RopeMaterialControl.razor` | Unreachable (stock tool property editor) | `DrnToolSheetMaterials` (UI Tools) | Q menu · Tools tab |
| `UI/Crosshair/CloudLoadRing.razor` | Vetoed | `DrnCloudActivity` (HUD) | HUD and world |
| `UI/DragDrop/DragHandler.razor` | Unreachable (stock Q menu drag) | Q menu (UI Spawn) | Q menu |
| `UI/Effects/EffectsHost.razor` | Unreachable (stock ToolsMenu, hidden) | none | — |
| `UI/Effects/EffectsList.razor` | Unreachable (stock ToolsMenu, hidden) | none | — |
| `UI/Effects/EffectsProperties.razor` | Unreachable (stock ToolsMenu, hidden) | none | — |
| `UI/FacePoser/FacePoseEditor.razor` | Unreachable (FacePoser tool is outside `DrnToolPolicy`) | none | — |
| `UI/FacePoser/FacePoseMorphRow.razor` | Unreachable (FacePoser tool is outside `DrnToolPolicy`) | none | — |
| `UI/Feed.razor` | Vetoed | `DrnEliminations` kill feed (Scoreboard) | Kill feed |
| `UI/HudLayer.razor` | Kept invisible (allowed container; stock elements vetoed by `DrnHudVeto`) | DarkRP HUD (HUD) | HUD and world |
| `UI/Inventory/Inventory.razor` | Vetoed | Inventory page, active hotbar (UI Inventory, HUD) | Inventory; Active hotbar |
| `UI/Nameplate.razor` | Vetoed | `DrnNameplate` (Scoreboard) | Nameplates |
| `UI/OwnerLabel/OwnerLabel.razor` | Vetoed (always, HUD 493…; U3-28) | `DrnOwnerLabel` (HUD) | Door / owner label |
| `UI/Pressable/PressableHud.razor` | Vetoed | `DrnUsePrompt` (HUD) | Use hints |
| `UI/Scoreboard.razor` | Vetoed | `DrnScoreboard` (Scoreboard) | Scoreboard; LocalRun 8 |
| `UI/ScoreboardRow.razor` | Vetoed | `DrnScoreboard` (Scoreboard) | Scoreboard |
| `UI/SpawnMenu/AiSettingsPage.razor` | Unreachable (stock Q menu) | none | — |
| `UI/SpawnMenu/CleanupPage.razor` | Unreachable (stock Q menu) | Q menu · Utilities (UI Spawn) | Q menu · Utilities |
| `UI/SpawnMenu/Dupes/DupesLocal.razor` | Unreachable (stock Q menu) | Q menu · Dupes (UI Spawn) | Q menu · Dupes |
| `UI/SpawnMenu/Dupes/LocalDupeIcon.razor` | Unreachable (stock Q menu) | Q menu · Dupes (UI Spawn) | Q menu · Dupes |
| `UI/SpawnMenu/Ents/BaseSpawnMenu.razor` | Unreachable (stock Q menu) | Q menu · Entities (UI Spawn) | Q menu |
| `UI/SpawnMenu/Ents/EntityListLocal.razor` | Unreachable (stock Q menu) | Q menu · Entities (UI Spawn) | Q menu |
| `UI/SpawnMenu/Ents/MountGamePanel.razor` | Unreachable (stock Q menu) | none | — |
| `UI/SpawnMenu/Ents/MountedEntityList.razor` | Unreachable (stock Q menu) | none | — |
| `UI/SpawnMenu/HudSettingsPage.razor` | Vetoed | Settings · HUD (Client UI) | Settings · HUD |
| `UI/SpawnMenu/LimitsPage.razor` | Unreachable (stock Q menu) | Build: help and planner (Protection) | Build: help and planner |
| `UI/SpawnMenu/Mounts/MountContent.razor` | Unreachable (stock Q menu) | none | — |
| `UI/SpawnMenu/Npcs/NpcWeaponPicker.razor` | Unreachable (stock Q menu) | none | — |
| `UI/SpawnMenu/PhysgunSettingsPage.razor` | Unreachable (stock Q menu) | Build: physics gun options (Protection) | Build: physics gun options |
| `UI/SpawnMenu/Props/BuilderPage.razor` | Unreachable (stock Q menu) | Q menu · Props (UI Spawn) | Q menu |
| `UI/SpawnMenu/SaveMenu.razor` | Unreachable (stock Q menu) | none | — |
| `UI/SpawnMenu/ServerSettingsPage.razor` | Unreachable (stock Q menu) | Staff admin · Settings (Staff Admin) | Staff admin |
| `UI/SpawnMenu/SpawnMenu.razor` | Vetoed and hidden (`DrnSpawnHide.scss`) | Q menu (UI Spawn) | Q menu; LocalRun 10 |
| `UI/SpawnMenu/Spawnlists/SpawnlistDragHandle.razor` | Unreachable (stock Q menu) | none | — |
| `UI/SpawnMenu/Spawnlists/SpawnlistFooter.razor` | Unreachable (stock Q menu) | none | — |
| `UI/SpawnMenu/Spawnlists/SpawnlistLayoutItem.razor` | Unreachable (stock Q menu) | none | — |
| `UI/SpawnMenu/Spawnlists/SpawnlistView.razor` | Unreachable (stock Q menu) | none | — |
| `UI/SpawnMenu/ToolMenuSearch.razor` | Unreachable (stock ToolsMenu) | Q menu · Tools tab (UI Tools) | Q menu · Tools tab |
| `UI/SpawnMenu/ToolsTab.razor` | Unreachable (stock ToolsMenu) | Q menu · Tools tab (UI Tools) | Q menu · Tools tab |
| `UI/SpawnMenu/UndoHistoryPage.razor` | Unreachable (stock Q menu) | Q menu · Utilities (UI Spawn) | Q menu · Utilities |
| `UI/SpawnMenu/UsersPage.razor` | Unreachable (stock Q menu) | Scoreboard and Staff admin · Players (Scoreboard, Staff Admin) | Staff admin |
| `UI/SpawnMenu/UtilitiesPage.razor` | Unreachable (stock Q menu) | Q menu · Utilities (UI Spawn) | Q menu · Utilities |
| `UI/SpawnMenu/UtilityTab.razor` | Unreachable (stock Q menu) | Q menu · Utilities (UI Spawn) | Q menu · Utilities |
| `UI/SpawnMenuHost.razor` | Kept invisible (allowed container; `DrnSpawnRouter` mounts the Q menu and C card) | Q menu, C card (UI Spawn, UI Tools) | Q menu; C card |
| `UI/SpawnMenuIcon.razor` | Unreachable (stock Q menu) | `DrnSpawnTile` (UI Spawn) | Q menu |
| `UI/ToolInfo/ToolInfoPanel.razor` | Vetoed | Tool helper card (UI Tools) | Tool helper card |
| `UI/ToolMenu/BuilderRadialMenu.razor` | Vetoed | Builder wheel (UI Tools) | Builder wheel |
| `UI/ToolPresets/ToolPresetBar.razor` | Unreachable (inside vetoed UISettingsPane) | `DrnToolPresets` (UI Tools) | Q menu · Tools tab |
| `UI/ToolPresets/ToolPresetEditor.razor` | Unreachable (inside vetoed UISettingsPane) | `DrnToolPresets` (UI Tools) | Q menu · Tools tab |
| `UI/Vitals/PickupFeed.razor` | Vetoed | `DrnPickups` (HUD) | HUD and world |
| `UI/Vitals/PickupRow.razor` | Vetoed | `DrnPickups` (HUD) | HUD and world |
| `UI/Vitals/Vitals.razor` | Vetoed | Vitals card (HUD) | Vitals card |
| `UI/Widgets/UICardDescription.razor` | Unreachable (stock Q menu) | none | — |
| `UI/Widgets/UIGroupedList.razor` | Unreachable (stock ToolsMenu) | none | — |
| `UI/Widgets/UILoadingState.razor` | Unreachable (stock Q menu) | Theme loading state | — |
| `UI/Widgets/UISettingsPane.razor` | Vetoed | tool sheet (UI Tools) | Q menu · Tools tab |

Totals: Vetoed 18, Kept invisible 3, Unreachable 55.

## DarkRP Next (121 files under `Code/Roleplay/`)

| File | Owner | Disposition | UI-Matrix row |
|---|---|---|---|
| `Client/CityHelp.razor` | Client UI | DRN screen: the M-menu shell frame and rail (old bodies retired, `Docs/QA/CityHelpRetirement.md`) | M-menu shell and rail |
| `Client/CityHelpPlaceholder.razor` | Client UI | DRN part: a rail destination whose page isn't built yet | M-menu shell and rail |
| `Client/CityKeyRelay.razor` | Client UI | DRN part: key relay inside the shell, no visuals | M-menu shell and rail |
| `Client/PrivateReplies.razor` | Client UI | DRN screen | Private replies |
| `Client/Interface/Build/DrnBuildEstimate.razor` | Protection | DRN part | Build: help and planner |
| `Client/Interface/Build/DrnBuildGuide.razor` | Protection | DRN screen | Build: help and planner |
| `Client/Interface/Build/DrnBuildHelp.razor` | Protection | DRN screen | Build: help and planner |
| `Client/Interface/Build/DrnBuilderAccess.razor` | Protection | DRN screen | Build: builder access |
| `Client/Interface/Build/DrnConstruction.razor` | Protection | DRN screen | Build: construction |
| `Client/Interface/Build/DrnPhysicsOptions.razor` | Protection | DRN screen | Build: physics gun options |
| `Client/Interface/Build/DrnQuickTools.razor` | Protection | DRN screen | Build: tool shortcuts and quick tools |
| `Client/Interface/Build/DrnToolShortcutView.razor` | Protection | DRN part | Build: tool shortcuts and quick tools |
| `Client/Interface/Combat/DrnAim.razor` | HUD | Deleted (bd00df81): unmounted Codex leftover, DrnCrosshair covers it | — |
| `Client/Interface/Combat/DrnAmmo.razor` | HUD | DRN screen (HUD element) | HUD and world (no row of its own) |
| `Client/Interface/Combat/DrnCloudActivity.razor` | HUD | DRN screen (in `drn_system.scene`) | HUD and world (no row of its own) |
| `Client/Interface/Combat/DrnDamageCue.razor` | HUD | DRN screen | LocalRun 12 (no UI-Matrix row) |
| `Client/Interface/Combat/DrnPickups.razor` | HUD | DRN screen | HUD and world (no row of its own) |
| `Client/Interface/Driving/DrnRideStatus.razor` | HUD | DRN screen | Vehicle HUD |
| `Client/Interface/HUD/DrnAfkWarning.razor` | HUD (Activities data) | DRN screen | Activities card, AFK warning and emote wheel |
| `Client/Interface/HUD/DrnCareOffer.razor` | HUD (Medical data) | DRN screen | Downed card and care offer |
| `Client/Interface/HUD/DrnCrosshair.razor` | HUD | DRN screen | Crosshair on screen |
| `Client/Interface/HUD/DrnCustodyCard.razor` | HUD (Government data) | DRN screen | Custody card |
| `Client/Interface/HUD/DrnDownedCard.razor` | HUD (Medical data) | DRN screen | Downed card and care offer |
| `Client/Interface/HUD/DrnEmergencyBanner.razor` | HUD (Government data) | DRN screen | Emergency banner |
| `Client/Interface/HUD/DrnJobAlert.razor` | HUD | DRN screen | Job alert |
| `Client/Interface/HUD/DrnMailMark.razor` | HUD (Communication data) | DRN screen | Mail mark |
| `Client/Interface/HUD/DrnNotices.razor` | HUD | DRN screen | Notices |
| `Client/Interface/HUD/DrnObjective.razor` | HUD | DRN screen | Objective |
| `Client/Interface/HUD/DrnPartyCard.razor` | HUD (Parties data) | DRN screen | Party card on the HUD |
| `Client/Interface/HUD/DrnPlayerHud.razor` | HUD | DRN screen | Vitals card; Cash and bank |
| `Client/Interface/HUD/DrnVoiceCard.razor` | HUD (Communication data) | DRN screen | Voice card |
| `Client/Interface/HUD/DrnWantedCard.razor` | HUD (Government data) | DRN screen | Wanted card |
| `Client/Interface/HUD/DrnWeaponBar.razor` | HUD | DRN screen | Active hotbar |
| `Client/Interface/Help/DrnHelpPage.razor` | UI Home | DRN screen | Help |
| `Client/Interface/Loading/DrnJoiningView.razor` | Addons | DRN screen | Loading |
| `Client/Interface/Loadouts/DrnInventoryPage.razor` | UI Inventory | DRN screen | Inventory; Hotbar editor |
| `Client/Interface/Loadouts/DrnItemManage.razor` | UI Inventory | DRN part | Inventory |
| `Client/Interface/Pages/Business/DrnBusinessPage.razor` | UI Commerce | DRN screen | Business page |
| `Client/Interface/Pages/Character/DrnAppearanceCard.razor` | UI Home | DRN part | Character |
| `Client/Interface/Pages/Character/DrnCharacterPage.razor` | UI Home | DRN screen | Character |
| `Client/Interface/Pages/City/DrnCityPage.razor` | UI City | DRN screen | City · Overview, Notices, Places, Budget, Government and Permits |
| `Client/Interface/Pages/Home/DrnHomePage.razor` | UI Home | DRN screen | Home |
| `Client/Interface/Pages/Jobs/DrnJobsPage.razor` | UI Commerce | DRN screen | Jobs |
| `Client/Interface/Pages/Messages/DrnMessagesPage.razor` | Communication | DRN screen | Messages |
| `Client/Interface/Pages/Party/DrnPartyPage.razor` | Parties | DRN screen | Party |
| `Client/Interface/Pages/Payments/DrnAtmOverlay.razor` | UI Commerce | DRN part (ATM host) | ATM |
| `Client/Interface/Pages/Payments/DrnAtmScreen.razor` | UI Commerce | DRN screen | ATM |
| `Client/Interface/Pages/Payments/DrnDonateCard.razor` | UI Commerce | DRN part | Payments |
| `Client/Interface/Pages/Payments/DrnPaymentsPage.razor` | UI Commerce | DRN screen | Payments |
| `Client/Interface/Pages/Property/DrnPropertyPage.razor` | UI City | DRN screen | Property |
| `Client/Interface/Pages/Shop/DrnShopPage.razor` | UI Commerce | DRN screen | Shop |
| `Client/Interface/Pages/Shop/DrnStockPanel.razor` | UI Commerce | DRN part | Business page (Stock) |
| `Client/Interface/Pages/Shop/DrnStoreOverlay.razor` | UI Commerce | DRN part (store screen host) | Store counter screen |
| `Client/Interface/Pages/Shop/DrnStoreScreen.razor` | UI Commerce | DRN screen | Store counter screen |
| `Client/Interface/RosterWorld/DrnNameplate.razor` | Scoreboard | DRN screen | Nameplates |
| `Client/Interface/RosterWorld/DrnNpcNameplate.razor` | Scoreboard | DRN screen | NPC nameplate |
| `Client/Interface/Scoreboard/DrnScoreboard.razor` | Scoreboard | DRN screen | Scoreboard; Scoreboard extras |
| `Client/Interface/Settings/DrnControlsSettings.razor` | Client UI | DRN part | Settings · Controls |
| `Client/Interface/Settings/DrnCrosshairSettings.razor` | Client UI | DRN part | Settings · Crosshair |
| `Client/Interface/Settings/DrnSettings.razor` | Client UI | DRN screen | Settings · Appearance, HUD, Hotbar, Notifications |
| `Client/Interface/Spawn/DrnBuilderWheel.razor` | UI Tools | DRN screen | Builder wheel |
| `Client/Interface/Spawn/DrnBuilderWheelTools.razor` | UI Tools | DRN part | Builder wheel |
| `Client/Interface/Spawn/DrnObjectCard.razor` | UI Tools | DRN screen | C card |
| `Client/Interface/Spawn/DrnSpawnCatalogue.razor` | UI Spawn | DRN screen | Q menu; Utilities; Dupes |
| `Client/Interface/Spawn/DrnSpawnTile.razor` | UI Spawn | DRN part | Q menu |
| `Client/Interface/Spawn/DrnSpawnToolsPage.razor` | UI Tools | DRN screen | Q menu · Tools tab |
| `Client/Interface/Spawn/DrnToolGuide.razor` | UI Tools | DRN screen | Tool helper card |
| `Client/Interface/Spawn/DrnToolPresets.razor` | UI Tools | DRN part | Q menu · Tools tab |
| `Client/Interface/Spawn/DrnToolSheetMaterials.razor` | UI Tools | DRN part | Q menu · Tools tab |
| `Client/Interface/Staff/DrnStaffAdminPage.razor` | Staff Admin | DRN screen | Staff admin |
| `Client/Interface/Staff/DrnStaffAdminProbe.razor` | Staff Admin | Dev only (dev probe, pinned by the StaffAdmin suite) | — |
| `Client/Interface/Staff/DrnStaffOverlay.razor` | Staff Admin | DRN screen | Staff overlays |
| `Client/Interface/Startup/DrnIntro.razor` | Addons | DRN screen | Intro |
| `Client/Interface/Startup/DrnStartupView.razor` | Addons | DRN screen | Startup |
| `Client/Interface/Theme/DrnBadge.razor` | Theme | Theme component | — |
| `Client/Interface/Theme/DrnBarOptions.razor` | Theme | Theme component | Settings · Hotbar |
| `Client/Interface/Theme/DrnBinding.razor` | Theme | Theme component | Settings · Controls |
| `Client/Interface/Theme/DrnButton.razor` | Theme | Theme component | — |
| `Client/Interface/Theme/DrnCard.razor` | Theme | Theme component | — |
| `Client/Interface/Theme/DrnColorPicker.razor` | Theme | Theme component | Settings · Crosshair; Build: physics gun options |
| `Client/Interface/Theme/DrnConfirmRow.razor` | Theme | Theme component | — |
| `Client/Interface/Theme/DrnDetailSlot.razor` | Theme | Theme component | — |
| `Client/Interface/Theme/DrnEmptyState.razor` | Theme | Theme component | — |
| `Client/Interface/Theme/DrnField.razor` | Theme | Theme component | — |
| `Client/Interface/Theme/DrnHeader.razor` | Theme | Theme component | — |
| `Client/Interface/Theme/DrnItemTile.razor` | Theme | Theme component | Inventory; Shop; Active hotbar |
| `Client/Interface/Theme/DrnListRow.razor` | Theme | Theme component | — |
| `Client/Interface/Theme/DrnPage.razor` | Theme | Theme component | every M-menu page |
| `Client/Interface/Theme/DrnPager.razor` | Theme | Theme component | — |
| `Client/Interface/Theme/DrnPreferences.razor` | Theme | Theme component (interface scale, theme and contrast preferences in the shell) | Settings · Appearance |
| `Client/Interface/Theme/DrnProgress.razor` | Theme | Theme component | — |
| `Client/Interface/Theme/DrnScrollArea.razor` | Theme | Theme component | LocalRun 45 (wheel scroll) |
| `Client/Interface/Theme/DrnSearch.razor` | Theme | Theme component | — |
| `Client/Interface/Theme/DrnSelect.razor` | Theme | Theme component | — |
| `Client/Interface/Theme/DrnSettingNote.razor` | Theme | Theme component | — |
| `Client/Interface/Theme/DrnSettingRow.razor` | Theme | Theme component | — |
| `Client/Interface/Theme/DrnStat.razor` | Theme | Theme component | — |
| `Client/Interface/Theme/DrnTabs.razor` | Theme | Theme component | — |
| `Client/Interface/Theme/DrnTextArea.razor` | Theme | Theme component | — |
| `Client/Interface/Theme/DrnThemeGallery.razor` | Theme | Dev only (component showcase, "not part of any player flow") | — |
| `Client/Interface/Theme/DrnToggle.razor` | Theme | Theme component | — |
| `Client/Interface/Theme/DrnWorkspace.razor` | Theme | Theme component | — |
| `Client/Interface/Theme/DrnWorkspaceNav.razor` | Theme | Theme component | — |
| `Client/Interface/World/DrnDoorLabel.razor` | HUD | DRN screen | Door / owner label |
| `Client/Interface/World/DrnOwnerLabel.razor` | HUD | DRN screen | Door / owner label; C card |
| `Client/Interface/World/DrnUsePrompt.razor` | HUD | DRN screen | Use hints |
| `Modules/Activities/Client/DrnActivitiesCard.razor` | Activities | DRN screen | Activities card, AFK warning and emote wheel |
| `Modules/Activities/Client/DrnEmoteWheel.razor` | Activities | DRN screen | Activities card, AFK warning and emote wheel |
| `Modules/Medical/Client/DrnTreatmentOverlay.razor` | Medical | DRN part (treatment host) | Treatment screen |
| `Modules/Medical/Client/DrnTreatmentScreen.razor` | Medical | DRN screen | Treatment screen |
| `Modules/Moderation/Client/DrnReportsPage.razor` | Scoreboard | DRN screen | Reports page |
| `Modules/Moderation/Client/Staff/DrnStaffPlayersPage.razor` | Scoreboard | DRN part | Reports page (Player actions) |
| `Modules/Moderation/Client/Staff/DrnStaffQueuePage.razor` | Scoreboard | DRN part | Reports page (staff Reports queue) |
| `Modules/Moderation/Client/Staff/DrnStaffUpdatesPage.razor` | Scoreboard | DRN part | Reports page (Private updates) |
| `Modules/Moderation/Client/StaffComposer.razor` | Scoreboard | DRN screen (Codex overlay, still opened from report actions) | Staff composer |
| `Modules/Moderation/Client/StaffInbox.razor` | Scoreboard | DRN screen (Codex overlay, session-local staff updates) | Staff inbox badge |
| `Modules/Services/Client/DrnServiceDeskOverlay.razor` | Services | DRN part (service desk host) | Service NPC screens |
| `Modules/Services/Client/DrnServiceDeskScreen.razor` | Services | DRN screen | Service NPC screens |
| `Modules/Services/Client/DrnServicesPage.razor` | Services | DRN screen | Services page |
| `Modules/Vehicles/Client/DrnGaragePage.razor` | Settings | DRN screen | Garage · My fleet, Find, Guest drivers, Borrowed passes |
| `Modules/Voting/Client/CivicBallotPanel.razor` | Addons | DRN screen | Ballot |

Totals at a927f36d: DRN screen 69, DRN part 21, Theme component 28, Dev only 2, Not mounted 1 (DrnAim, since deleted in bd00df81).

### Gaps this inventory found

These are routed through Release Audit; QA adds the UI-Matrix rows once owners confirm them.

- **No UI-Matrix row yet: closed.** HUD's seven (custody, emergency, wanted, job alert, objective, mail mark, voice) and Scoreboard's three (NPC nameplate, staff composer, staff inbox) got rows from their owners' states. HUD's `DrnAmmo`, `DrnCloudActivity`, `DrnPickups` and `DrnDamageCue` still sit only under the general HUD rows or LocalRun.
- **Not mounted: closed.** HUD deleted `DrnAim` in bd00df81.

### Deleted

Old CityHelp bodies and Codex screens removed since the port are logged with their commits in `Docs/QA/CityHelpRetirement.md`, plus the UI-Matrix rows marked "deleted": Equipment (merged into Inventory), DrnFirstSteps (c8aac0e) and Build: removed panels. `CityNotices` is a forwarding stub with no Razor file (HUD d202721, pinned by `SandboxUiChecks`).

## Original 33 Codex journeys (U1-22)

The source is Codex `sh/work/DRN-Integration-199/journeys.json` (the same 33 records as `DRN-Integration-197/journeys-final.json`), read only. Each record is mapped to the rows that now carry it, or retired with a reason. The key is the Codex journey key.

| # | Journey key | Codex surface | Now carried by | State |
|---|---|---|---|---|
| 1 | journey-d637496573c3709e4034 | CityHelp: open, switch, back, escape, look around | UI-Matrix "M-menu shell and rail"; LocalRun 23, 55 | carried |
| 2 | journey-1164a39d851f75247bbd | CityOverlay: same | LocalRun 55 (Escape closes only the top layer); UI-Matrix "M-menu shell and rail" | carried |
| 3 | journey-d3f6e0952fc731513eb3 | GuideShortcut: same | UI-Matrix "Home" (Change job, Building guide); LocalRun 24 | carried |
| 4 | journey-94e48077924489e6c3e7 | CityReader: long text, unread, expiry, privacy | UI-Matrix "City · Notices"; LocalRun 44 | carried (the reader body is retired; its text lives in City · Notices) |
| 5 | journey-6f428837c206d136f166 | CityNotices: same | UI-Matrix "City · Notices"; LocalRun 44, 45 | carried |
| 6 | journey-aca960d16fc93ac8f256 | PrivateReplies: same | UI-Matrix "Private replies" | carried, not seen |
| 7 | journey-dedb9cc4e16472a4f7d7 | JobPicker: select, navigate, complete, result | UI-Matrix "Jobs"; LocalRun 2, 24 | carried |
| 8 | journey-b2605a86c61845f39b07 | CourierIndicator | LocalRun 83 (courier hand-over and pay); UI-Matrix "Services page" | carried |
| 9 | journey-87e7a8350301447a82f9 | DowntownServices | UI-Matrix "Services page" and "Service NPC screens"; LocalRun 81–83 | carried |
| 10 | journey-eb938d02f1c74714a01b | CityHelp topic panels: search, select, confirm or cancel, stale quote | UI-Matrix "Shop", "Store counter screen"; LocalRun 53 | carried (topic panels retired, `CityHelpRetirement.md`) |
| 11 | journey-b37329b3345962a1ea05 | GameManager.Food.Client | LocalRun 6, 39 | carried |
| 12 | journey-1bc7aacb17c5f54224ee | PaymentForm | UI-Matrix "Payments"; LocalRun 38 | carried |
| 13 | journey-0e699aa2c8b06f87e72f | GaragePanel: own, guest, empty, expired invite, return | UI-Matrix "Garage" (four rows); LocalRun 19, 20, 40 | carried |
| 14 | journey-8dcf6e24428d407b0146 | AppearanceEditor: change, preview, cancel, restore, refusal | UI-Matrix "Character"; LocalRun 25 | carried |
| 15 | journey-1ba5904c9e3d46782ab2 | AppearanceRecall | UI-Matrix "Character"; LocalRun 25 | carried |
| 16 | journey-afd363fd18be935f9bd9 | CivicBallotPanel: eligible, unavailable, already submitted | UI-Matrix "Ballot"; LocalRun 22, 37 | carried |
| 17 | journey-84084df098d4e93e8f74 | CivicBallotView | UI-Matrix "Ballot"; LocalRun 37 | carried (merged into CivicBallotPanel) |
| 18 | journey-06afc6baeb97c88b39a5 | ReportPanel: alert, compose, cancel, claim, resolve, return | UI-Matrix "Reports page" | carried |
| 19 | journey-71ba0c771dc085bef23e | ReportDesk | UI-Matrix "Reports page" (staff Reports queue) | carried |
| 20 | journey-cc3d25f8e0376ad00852 | StaffComposer | UI-Matrix "Staff composer" | carried, not seen |
| 21 | journey-14a70f129b7e792af38b | StaffInbox | UI-Matrix "Staff inbox badge" | carried, not seen |
| 22 | journey-cf090dc15e6b72085e8d | StaffText | UI-Matrix "Reports page" (Private updates) | carried |
| 23 | journey-5c1d9ad3f6ff226af945 | GameManager.StaffMessages.Client | UI-Matrix "Reports page" | carried |
| 24 | journey-173a36d1822760990cb8 | Theme: persistent colours across surfaces | every UI-Matrix "Theme" and "High contrast" column; LocalRun 36, 57 | carried |
| 25 | journey-bc0ec95dac052cb8510d | HUD: stable HUD, notifications, pickups, prompts | UI-Matrix "HUD and world" rows | carried |
| 26 | journey-81f2a76506fd1b3f01c2 | Scoreboard: live roster | UI-Matrix "Scoreboard"; LocalRun 8 | carried |
| 27 | journey-a24def3a9f3c80e52796 | Property / locks: revocation while a lock prompt is open | LocalRun 21 (lock sync) | partly carried: revocation-during-prompt has no row; QA adds LocalRun row 84 |
| 28 | journey-757996f8405a4052d6c9 | Property / shared access: expired access during a pending door action | none | open: QA adds LocalRun row 85 |
| 29 | journey-49c6248d6791fc0dae63 | Salaries: job change through the next private pay update | none | open: QA adds LocalRun row 86 |
| 30 | journey-bd7fa12665300d6c69d9 | Receipts: cancellation and rejection through the next receipt, no replay | Banking-Coverage.md (journaled once); LocalRun 50 (no double transfer) | carried |
| 31 | journey-9043013e4e11d98e43dc | Rewards: delivery outcome and reward after a job change | LocalRun 83 | partly carried: "after a job change" folded into row 86 |
| 32 | journey-6fd3e64284bf381c67e3 | Passengers: seat access before and after an invitation expires | UI-Matrix "Garage · Borrowed passes" | open: QA adds LocalRun row 87 |
| 33 | journey-61c94a8f356b23989f5b | Notices: withdraw a notice while its linked action is shown | UI-Matrix "City · Notices" | open: QA adds LocalRun row 88 |

Summary: 27 carried, 2 partly carried, 4 open. The four open records and the two partial ones are carried by LocalRun rows 84–88; StaffComposer and StaffInbox got UI-Matrix rows from Scoreboard's states. None is retired: every obligation still names a live DarkRP Next surface.
