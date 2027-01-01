# The functions of the game of the player

A test writes this page: do not change it by hand. Una prueba escribe esta página: no se cambia a mano.

How each one is called comes from the table with which Scarlett calls the game: 2127 of 2786. The others have the arguments that they have in FiveM, and the ones that begin with `Scarlett` are for our own resources. `= 0` is what is used when you do not say it. Instead of `x, y, z` a `vector3` also goes.

89 have an example, from `/lab functions` ([scarlett-lab](../../bazaar/scarlett-lab/functions_client.lua)), that runs every time that Scarlett changes with a game that is not the real one. Whether somebody has seen them work in the real one is in [FUNCTIONS.md](FUNCTIONS.md).

En español: cómo se llama cada función sale de la tabla con la que Scarlett llama al juego. Las que están en blanco llevan los mismos argumentos que en FiveM. 89 tienen un ejemplo, que se ejecuta cada vez que Scarlett cambia con un juego que no es el de verdad. Si alguien las ha visto funcionar en el de verdad está en [FUNCTIONS.md](FUNCTIONS.md).

| Function | How it is called, and what it answers | Example |
|---|---|---|
| `ActivateAudioSlowmoMode` | `(whole or name = 0)` |  |
| `ActivateInteriorEntitySet` | `(whole or name = 0, whole or name = 0, whole or name = 0, yes/no = 0)` |  |
| `ActivatePhysics` | `(entity)` |  |
| `AddAmbientAvoidanceRestriction` | `(whole or name = 0, hash = 0, whole or name = 0, hash = 0, hash = 0, hash = 0, whole or name = 0, anything = 0)` |  |
| `AddAmbientSpawnRestriction` | `(whole or name = 0, hash = 0, whole or name = 0, whole or name = 0, whole or name = 0, whole or name = 0, whole or name = 0)` |  |
| `AddAmmoToPed` |  |  |
| `AddAudioSubmixOutput` |  |  |
| `AddBlipForArea` |  |  |
| `AddBlipForCoord` | `(x, y, z) -> whole` |  |
| `AddBlipForEntity` | `(entity) -> whole` | `mark(test, AddBlipForEntity(who))` |
| `AddBlipForRadius` |  |  |
| `AddBloodPool` | `(x, y, z = 0, anything = 0)` |  |
| `AddBloodPool2` | `(x, y, z = 0, number = 0, number = 0, number = 0, anything = 0, anything = 0, yes/no = 0)` |  |
| `AddBloodPoolsForPed` | `(entity)` |  |
| `AddBloodPoolsForPedWithParams` | `(entity, number = 0, number = 0, number = 0, whole or name = 0)` |  |
| `AddBoundsToAggregateVolume` | `(whole or name = 0, whole or name = 0)` |  |
| `AddConvarChangeListener` |  |  |
| `AddCoverPoint` | `(whole or name = 0, x, y, z = 0, heading = 0, whole or name = 0, whole or name = 0, whole or name = 0, yes/no = 0) -> whole` |  |
| `AddDispatchSpawnBlockingArea` | `(whole or name = 0) -> whole` |  |
| `AddDoorToSystem` |  |  |
| `AddEntityToAudioMixGroup` | `(entity, whole or name = 0, number = 0)` |  |
| `AddEntityToEntityMask` | `(entity, whole or name = 0)` |  |
| `AddEntityToEntityMaskWithIntensity` | `(entity, whole or name = 0, number = 0)` |  |
| `AddEntityTrackingTrails` | `(entity)` |  |
| `AddEventHandler` |  |  |
| `AddExplosion` | `(x, y, z = 0, whole or name = 0, number = 0, yes/no = 0, yes/no = 0, number = 0)` | `turns(test, 8000, function() AddExplosion(at.x, at.y, at.z, 2, 1.0, true, false, 1.0) end)` |
| `AddExplosionWithUserVfx` | `(x, y, z = 0, whole or name = 0, hash = 0, number = 0, yes/no = 0, yes/no = 0, number = 0)` |  |
| `AddFleeTargetCoords` | `(entity, x, y, z = 0, number = 0)` |  |
| `AddFleeTargetPed` | `(entity, entity, number = 0)` |  |
| `AddInteractionOption` | `(whole or name = 0, hash = 0) -> whole` |  |
| `AddNavmeshBlockingObject` | `(x, y, z = 0, x, y, z = 0, heading = 0, anything = 0, whole or name = 0) -> whole` |  |
| `AddNavmeshBlockingVolume` | `(whole or name = 0, whole or name = 0) -> yes/no` |  |
| `AddNavmeshRequiredRegion` | `(number = 0, number = 0, number = 0)` |  |
| `AddNetEventHandler` |  |  |
| `AddOwnedExplosion` | `(entity, x, y, z = 0, whole or name = 0, number = 0, yes/no = 0, yes/no = 0, number = 0)` |  |
| `AddPedStayOutVolume` | `(entity, whole or name = 0) -> whole` |  |
| `AddPedToConversation` | `(whole or name = 0, entity, whole or name = 0)` |  |
| `AddPetrolTrailDecalInfo` | `(x, y, z = 0, number = 0)` |  |
| `AddPopMultiplierArea` |  |  |
| `AddPopMultiplierSphere` |  |  |
| `AddPropSetForVehicle` | `(entity, hash = 0)` |  |
| `AddRelationshipGroup` | `(hash) -> yes/no, hash` |  |
| `AddScenarioBlockingVolume` | `(whole or name = 0, anything = 0, whole or name = 0) -> whole` |  |
| `AddStateBagChangeHandler` |  |  |
| `AddTextComponentAppTitle` |  |  |
| `AddTextComponentFloat` |  |  |
| `AddTextComponentFormattedInteger` |  |  |
| `AddTextComponentInteger` |  |  |
| `AddTextComponentScaleform` |  |  |
| `AddTextComponentString` |  | `AddTextComponentString(tostring(what))` |
| `AddTextComponentSubstringKeyboardDisplay` |  |  |
| `AddTextComponentSubstringPlayerName` |  | `AddTextComponentSubstringPlayerName('Scarlett, a notice')` |
| `AddTextComponentSubstringTextLabel` |  |  |
| `AddTextComponentSubstringWebsite` |  |  |
| `AddTextEntry` |  |  |
| `AddTextEntryByHash` |  |  |
| `AddToClockTime` | `(whole or name = 0, whole or name = 0, whole or name = 0)` |  |
| `AddVegModifierSphere` | `(x, y, z = 0, number = 0, whole or name = 0, whole or name = 0, entity = 0) -> whole` |  |
| `AddVegModifierZone` | `(whole or name = 0, whole or name = 0, whole or name = 0, entity = 0) -> whole` |  |
| `AddVehicleStuckCheckWithWarp` | `(entity, number = 0, whole or name = 0, yes/no = 0, yes/no = 0, yes/no = 0, whole or name = 0)` |  |
| `AddVehicleUpsidedownCheck` | `(entity)` |  |
| `AdvanceClockTimeTo` | `(whole or name = 0, whole or name = 0, whole or name = 0)` |  |
| `AllowMotionBlurDecay` | `(whole or name = 0, yes/no = 0)` |  |
| `AnimpostfxGetStackhash` | `(whole or name = 0) -> hash` |  |
| `AnimpostfxIsPreloadingByStackhash` | `(hash = 0) -> yes/no` |  |
| `AnimpostfxIsRunning` |  |  |
| `AnimpostfxIsStackhashPlaying` | `(hash = 0) -> yes/no` |  |
| `AnimpostfxPlay` |  |  |
| `AnimpostfxPlayTag` | `(hash = 0)` |  |
| `AnimpostfxPreloadPostfxByStackhash` | `(hash = 0)` |  |
| `AnimpostfxSetPotency` | `(whole or name = 0, whole or name = 0, number = 0)` |  |
| `AnimpostfxSetStrength` | `(whole or name = 0, number = 0)` |  |
| `AnimpostfxStop` |  |  |
| `AnimpostfxStopAll` | `()` |  |
| `AnimpostfxStopStackhashPostfx` | `(hash = 0)` |  |
| `AnimpostfxStopTag` | `(whole or name = 0)` |  |
| `ApplyDamageToPed` | `(entity, whole)` |  |
| `ApplyForceToEntity` | `(entity, whole or name = 0, x, y, z = 0, x, y, z = 0, whole or name = 0, yes/no = 0, yes/no = 0, yes/no = 0, yes/no = 0, yes/no = 0)` |  |
| `ApplyForceToEntityCenterOfMass` | `(entity, whole or name = 0, x, y, z = 0, anything = 0, yes/no = 0, yes/no = 0, yes/no = 0)` |  |
| `ApplyPedDamagePack` | `(entity, hash = 0, number = 0, number = 0)` |  |
| `AreAllAmbientPedReservationsReady` | `() -> yes/no` |  |
| `AreAllNavmeshRegionsLoaded` | `() -> yes/no` |  |
| `AreAllVehicleWindowsIntact` | `(entity) -> yes/no` |  |
| `AreAnyLawPedsInvestigating` | `(player, yes/no = 0)` |  |
| `AreAnyVehicleSeatsFree` | `(entity, yes/no = 0) -> yes/no` |  |
| `AreLawPedsEnabledForTrain` | `(entity) -> yes/no` |  |
| `ArePlaneControlPanelsIntact` | `(entity, anything = 0) -> yes/no` |  |
| `ArePlanePropellersIntact` | `(entity) -> yes/no` |  |
| `AreWingsOfPlaneIntact` | `(entity) -> yes/no` |  |
| `AreWitnessesActive` | `(player) -> yes/no` |  |
| `AssistedMovementSetRouteProperties` | `(whole or name = 0, whole or name = 0)` |  |
| `AttachCamToEntity` | `(whole, entity, x, y, z, yes/no = 1)` |  |
| `AttachCamToPedBone` | `(whole, entity, whole, x, y, z, yes/no = 1)` |  |
| `AttachContainerToHandlerFrameWhenLinedUp` | `(entity, entity)` |  |
| `AttachEntityToEntity` | `(entity, entity, whole = 0, x, y, z, x, y, z in degrees, yes/no = 0, yes/no = 0, yes/no = 0, yes/no = 0, whole = 2)` | `turns(test, 8000, function() AttachEntityToEntity(it, me(), 0, 0.0, 0.0, 1.3, 0.0, 0.0, 0.0, false, false, false, false, 2, true) end,` |
| `AttachVehicleOnToTrailer` | `(entity, entity, whole or name = 0)` |  |
| `AttachVehicleToTrailer` | `(entity, entity, number = 0)` |  |
| `AttachVolumeToEntity` | `(whole or name = 0, entity, x, y, z = 0, x, y, z in degrees = 0, whole or name = 0, yes/no = 0)` |  |
| `AudioIsMusicPlaying` | `() -> yes/no` |  |
| `Await` |  |  |
| `BeginTextCommandDisplayHelp` |  | `BeginTextCommandDisplayHelp('STRING')` |
| `BeginTextCommandDisplayText` |  |  |
| `BeginTextCommandGetNumberOfLinesForString` |  |  |
| `BeginTextCommandGetScreenWidthOfDisplayText` |  |  |
| `BeginTextCommandGetWidth` |  |  |
| `BeginTextCommandLineCount` |  |  |
| `BeginTextCommandPrint` |  |  |
| `BeginTextCommandSetBlipName` |  |  |
| `BeginTextCommandThefeedPost` |  | `BeginTextCommandThefeedPost('STRING')` |
| `BlipAddForCoords` | `(hash, x, y, z) -> whole` |  |
| `BlipAddForEntity` | `(hash, entity, hash = 0, whole = 0, x, y, z = 0, yes/no = 0) -> whole` |  |
| `BlipAddForRadius` | `(hash = 0, x, y, z = 0, number = 0, yes/no = 0) -> whole` |  |
| `BlipAddForStyle` | `(hash = 0) -> whole` |  |
| `BlipAddForVolume` | `(hash = 0, whole or name = 0, yes/no = 0) -> whole` |  |
| `BlipAddModifier` | `(whole or name = 0, hash = 0) -> yes/no` |  |
| `BlipAddStyle` | `(whole or name = 0, hash = 0) -> yes/no` |  |
| `BlipOverrideColour` | `(whole, yes/no, hash = 0) -> yes/no` |  |
| `BlipRemoveModifier` | `(whole or name = 0, hash = 0) -> yes/no` |  |
| `BlipSetStyle` | `(whole or name = 0, hash = 0) -> yes/no` |  |
| `BlipSiren` | `(entity)` |  |
| `BlockPickupFromPlayerCollection` | `(entity, yes/no = 0)` |  |
| `BlockPickupObjectLight` | `(entity, yes/no = 0)` |  |
| `BreakAllObjectFragmentBones` | `(entity)` |  |
| `BreakEntityGlass` | `(entity, x, y, z = 0, number = 0, x, y, z = 0, anything = 0, whole or name = 0, yes/no = 0)` |  |
| `BringVehicleToHalt` | `(entity, number = 0, whole or name = 0, yes/no = 0, yes/no = 0)` |  |
| `BusyspinnerIsOn` | `() -> yes/no` |  |
| `BusyspinnerOff` | `()` |  |
| `CanAnchorBoatHere` | `(entity) -> yes/no` |  |
| `CanPedHearTargetPed` | `(entity, entity) -> yes/no` |  |
| `CanPedInCombatSeeTarget` | `(entity, entity) -> yes/no` |  |
| `CanPedSeePedCached` | `(entity, entity) -> hash` |  |
| `CanPlayerStartCommerceSession` |  |  |
| `CanUseWeaponOnParachute` | `(whole or name = 0) -> yes/no` |  |
| `CancelAllPoliceReports` | `()` |  |
| `CancelEvent` |  |  |
| `CancelMusicEvent` | `(whole or name = 0) -> yes/no` |  |
| `CastRayPointToPoint` |  |  |
| `ChalIsGoalActive` | `(hash = 0, hash = 0) -> yes/no` |  |
| `ChalMissionIsGoalComplete` | `(hash = 0, hash = 0) -> yes/no` |  |
| `ChangePedStamina` | `(entity, number = 0) -> yes/no` |  |
| `Citizen` |  |  |
| `ClearAllBlipRoutes` |  |  |
| `ClearAllHelpMessages` |  |  |
| `ClearAllPedProps` |  |  |
| `ClearAllSeatPreferenceSlots` | `(entity)` |  |
| `ClearAreaOfPeds` | `(x, y, z = 0, number = 0, yes/no = 0, yes/no = 0, yes/no = 0)` |  |
| `ClearBlip` | `(whole or name = 0) -> yes/no` |  |
| `ClearConversationHistory` | `()` |  |
| `ClearConversationHistoryForScriptedConversation` | `(whole or name = 0)` |  |
| `ClearDrawOrigin` |  |  |
| `ClearEntityLastDamageEntity` | `(entity)` |  |
| `ClearEntityLastWeaponDamage` | `(entity)` |  |
| `ClearFacialIdleAnimOverride` | `(entity)` |  |
| `ClearFloatingHelp` | `(whole or name = 0, whole or name = 0)` |  |
| `ClearFocus` | `()` |  |
| `ClearGpsPlayerWaypoint` | `()` |  |
| `ClearHdArea` | `()` |  |
| `ClearHelp` |  |  |
| `ClearInteractionFlag` | `(whole or name = 0)` |  |
| `ClearInterval` |  |  |
| `ClearItemset` | `(whole or name = 0)` |  |
| `ClearLastDrivenVehicle` | `()` |  |
| `ClearOverrideWeather` | `()` |  |
| `ClearPausemapCoords` | `()` |  |
| `ClearPedBloodDamage` | `(entity)` |  |
| `ClearPedBloodDamageByZone` | `(entity, whole or name = 0)` |  |
| `ClearPedCombatStyle` | `(entity, whole or name = 0)` |  |
| `ClearPedCombatStyleMod` | `(entity, hash = 0)` |  |
| `ClearPedDamageDecalByZone` | `(entity, whole or name = 0, whole or name = 0)` |  |
| `ClearPedDecorations` | `(entity)` |  |
| `ClearPedDesiredLocoMotionType` | `(entity)` |  |
| `ClearPedEnvDirt` | `(entity)` |  |
| `ClearPedLastWeaponDamage` | `(entity)` |  |
| `ClearPedProp` |  | `end, function() ClearPedProp(me(), 0) end)` |
| `ClearPedSecondaryTask` | `(entity)` |  |
| `ClearPedTargetActionDisableFlag` | `(entity, whole or name = 0)` |  |
| `ClearPedTasks` | `(entity, yes/no = 0)` | `turns(test, 5000, function() TaskHandsUp(who, -1, me(), -1, false) end, function() ClearPedTasks(who) end)` |
| `ClearPedTasksImmediately` | `(entity, yes/no = 0, yes/no = 0)` |  |
| `ClearPedWetness` | `(entity)` |  |
| `ClearPlayerWantedLevel` | `(player)` |  |
| `ClearPopControlSphere` | `()` |  |
| `ClearPrints` |  |  |
| `ClearRagdollBlockingFlags` | `(entity, hash = 0)` |  |
| `ClearRoomForEntity` | `(entity)` |  |
| `ClearScenarioSpawnHistory` | `()` |  |
| `ClearTimecycleModifier` | `()` |  |
| `ClearTimeout` |  |  |
| `ClearTvChannelPlaylist` | `(whole or name = 0)` |  |
| `ClearVehicleCustomPrimaryColour` |  |  |
| `ClearVehicleCustomSecondaryColour` |  |  |
| `ClearVehicleGeneratorAreaOfInterest` | `()` |  |
| `ClearVehiclePetroltankFireCulprit` | `(entity)` |  |
| `ClearVehicleRouteHistory` | `(entity)` |  |
| `ClearVehicleTasks` | `(entity)` |  |
| `ClearVehicleTasksSecondary` | `(entity)` |  |
| `ClearWeatherTypePersist` | `()` |  |
| `CloseAllUiapps` | `() -> yes/no` |  |
| `CloseListMenu` | `()` |  |
| `CloseSequenceTask` | `(whole or name = 0)` |  |
| `CollectableCategoryGetNumCollectables` | `(hash = 0, hash = 0) -> whole` |  |
| `CollectableCategoryGetNumFound` | `(hash = 0, hash = 0) -> whole` |  |
| `CollectableCategoryGetNumTurnedIn` | `(hash = 0, hash = 0) -> whole` |  |
| `CollectableGetCategory` | `(hash = 0) -> hash` |  |
| `CollectableGetNumFound` | `(hash = 0) -> whole` |  |
| `CollectableGetNumTurnedIn` | `(hash = 0) -> whole` |  |
| `CollectableGetSubcategory` | `(hash = 0) -> hash` |  |
| `ComputePedMoveBlendRatioForMaxSpeed` | `(entity, number = 0) -> number` |  |
| `ControlLandingGear` | `(entity, whole or name = 0)` |  |
| `Cos` |  |  |
| `CountPedsInCombatWithTarget` | `(entity, hash = 0) -> whole` |  |
| `CountPedsInCombatWithTargetWithinRadius` | `(entity, x, y, z = 0, number = 0, whole or name = 0) -> whole` |  |
| `CreateAntiGriefVolume` | `(hash = 0, x, y, z = 0, x, y, z in degrees = 0, x, y, z = 0, anything = 0) -> whole` |  |
| `CreateAudioSubmix` |  |  |
| `CreateCam` | `(hash, yes/no = 0) -> whole` |  |
| `CreateCamWithParams` | `(hash, x, y, z, x, y, z in degrees, number, yes/no = 0, whole = 2) -> whole` | `local cam = CreateCamWithParams('DEFAULT_SCRIPTED_CAMERA', at.x + 4.0, at.y + 4.0, at.z + 5.0, 0.0, 0.0, 0.0, fov or 50.0, false, 2)` |
| `CreateCamera` | `(hash, yes/no = 0) -> whole` |  |
| `CreateCameraWithParams` | `(hash, x, y, z, x, y, z in degrees, number, yes/no = 0, whole = 2) -> whole` |  |
| `CreateCheckpoint` |  |  |
| `CreateColshapeCircle` |  |  |
| `CreateColshapeCuboid` |  |  |
| `CreateColshapeCylinder` |  |  |
| `CreateColshapePolygon` |  |  |
| `CreateColshapeRectangle` |  |  |
| `CreateColshapeSphere` |  |  |
| `CreateDui` |  |  |
| `CreateFootpathTrail` | `(entity, whole or name = 0, yes/no = 0, number = 0, number = 0, yes/no = 0, number = 0, number = 0, number = 0, number = 0, yes/no = 0, yes/no = 0) -> yes/no` |  |
| `CreateGravityWell` | `(whole or name = 0, entity, number = 0, number = 0, number = 0, number = 0, number = 0, number = 0, yes/no = 0) -> whole` |  |
| `CreateGuardZoneForEntity` | `(whole or name = 0, x, y, z = 0) -> yes/no` |  |
| `CreateItemset` | `(yes/no = 0) -> whole` |  |
| `CreateLawDispatchResponseForCoords` | `(player, x, y, z = 0, whole or name = 0, whole or name = 0, hash = 0, whole or name = 0, yes/no = 0) -> whole` |  |
| `CreateMobilePhoneForPed` | `(entity, whole, number = 0, yes/no = 0, model, yes/no = 0)` |  |
| `CreateModelHide` |  |  |
| `CreateModelHideExcludingScriptObjects` |  |  |
| `CreateNewScriptedConversation` | `(whole or name = 0) -> yes/no` |  |
| `CreateObject` |  | `return CreateObject(Config.thing, at.x, at.y, at.z + (up or 0.0) - 0.9, false, false, false)` |
| `CreateObjectNoOffset` |  |  |
| `CreatePed` |  | `return CreatePed(4, GetEntityModel(me()), at.x, at.y, at.z, (GetEntityHeading(me()) + (turn or 180.0)) % 360.0, false, false)` |
| `CreatePedInsideVehicle` |  |  |
| `CreatePersistentCharacter` | `(hash = 0) -> entity` |  |
| `CreatePickUpRopeForCargobob` | `(entity, anything = 0)` |  |
| `CreateScenarioPointHash` | `(entity, hash = 0, x, y, z = 0, heading = 0, anything = 0, number = 0, yes/no = 0) -> entity` |  |
| `CreateScenarioPointHashAttachedToEntity` | `(entity, entity, hash = 0, x, y, z = 0, heading = 0, anything = 0, number = 0, yes/no = 0) -> entity` |  |
| `CreateScriptRenderTarget` | `(whole, whole, whole = 28, yes/no = 0) -> whole` |  |
| `CreateThread` |  |  |
| `CreateThreadNow` |  |  |
| `CreateTrackedPoint` | `() -> hash` |  |
| `CreateVehicle` |  | `return CreateVehicle(Config.car, at.x, at.y, at.z + 0.3, (GetEntityHeading(me()) + 270.0) % 360.0, false, false)` |
| `CreateVolumeAggregate` | `() -> whole` |  |
| `CreateVolumeByHash` | `(hash = 0, x, y, z = 0, x, y, z in degrees = 0, x, y, z = 0) -> whole` |  |
| `CuffPed` | `(entity)` |  |
| `CutGameplayCamToRelativeHeadingAndPitch` | `(heading = 0, heading = 0)` |  |
| `DamageObjectFragmentByIndex` | `(entity, whole or name = 0)` |  |
| `DatabindingAddDataBoolByHash` | `(whole or name = 0, hash = 0, yes/no = 0) -> hash` |  |
| `DatabindingAddDataContainerByHash` | `(whole or name = 0, hash = 0) -> hash` |  |
| `DatabindingAddDataFloat` | `(whole or name = 0, whole or name = 0, number = 0) -> hash` |  |
| `DatabindingAddDataIntByHash` | `(whole or name = 0, hash = 0, whole or name = 0) -> hash` |  |
| `DatabindingReadDataBool` | `(whole or name = 0) -> yes/no` |  |
| `DatabindingReadInt` | `(whole or name = 0) -> whole` |  |
| `DatabindingRemoveDataEntry` | `(hash = 0)` |  |
| `DatabindingWriteDataBool` | `(whole or name = 0, yes/no = 0)` |  |
| `DatabindingWriteDataFloat` | `(whole or name = 0, number = 0)` |  |
| `DatabindingWriteDataInt` | `(whole or name = 0, whole or name = 0)` |  |
| `DeactivateAudioSlowmoMode` | `(whole or name = 0)` |  |
| `DeactivateGoalContext` | `(whole or name = 0)` |  |
| `DeactivateInteriorEntitySet` | `(whole or name = 0, whole or name = 0, yes/no = 0)` |  |
| `DecorExistOn` | `(entity, whole or name = 0) -> yes/no` |  |
| `DecorGetBool` | `(entity, whole or name = 0) -> yes/no` |  |
| `DecorGetFloat` |  |  |
| `DecorGetInt` | `(entity, whole or name = 0) -> whole` |  |
| `DecorIsRegisteredAsType` | `(whole or name = 0, whole or name = 0) -> yes/no` |  |
| `DecorRegister` | `(whole or name = 0, whole or name = 0)` |  |
| `DecorRegisterLock` |  |  |
| `DecorRegisterNetworked` | `(whole or name = 0, whole or name = 0, yes/no = 0)` |  |
| `DecorRemove` | `(entity, whole or name = 0) -> yes/no` |  |
| `DecorSetBool` | `(entity, whole or name = 0, yes/no = 0) -> yes/no` |  |
| `DecorSetFloat` |  |  |
| `DecorSetInt` | `(entity, whole or name = 0, whole or name = 0) -> yes/no` |  |
| `DecorSetString` | `(entity, whole or name = 0, whole or name = 0) -> yes/no` |  |
| `DecorSetTime` | `(entity, whole or name = 0, whole or name = 0) -> yes/no` |  |
| `DeleteAllTrains` | `()` |  |
| `DeleteCheckpoint` |  |  |
| `DeleteColshape` |  |  |
| `DeleteEntity` | `(entity)` |  |
| `DeleteFunctionReference` |  |  |
| `DeleteIncident` | `(whole or name = 0)` |  |
| `DeleteObject` | `(entity)` |  |
| `DeletePed` | `(entity)` |  |
| `DeletePerschar` | `(entity)` |  |
| `DeletePropSet` | `(entity, yes/no = 0, anything = 0)` |  |
| `DeleteResourceKvp` |  |  |
| `DeleteResourceKvpNoSync` |  |  |
| `DeleteScriptRenderTarget` | `(whole)` |  |
| `DeleteVehicle` | `(entity)` |  |
| `DeleteVolume` | `(whole or name = 0)` |  |
| `DestroyCam` | `(whole, yes/no = 0)` | `DestroyCam(cam, false)` |
| `DestroyDui` |  |  |
| `DestroyItemset` | `(whole or name = 0)` |  |
| `DestroyMobilePhoneForPed` | `(entity, yes/no = 0, yes/no = 0)` |  |
| `DestroyTrackedPoint` | `(whole or name = 0)` |  |
| `DetachCam` | `(whole or name = 0)` |  |
| `DetachCarriableEntity` | `(entity, anything = 0, yes/no = 0)` |  |
| `DetachEntity` | `(entity, yes/no = 1, yes/no = 1)` | `function() DetachEntity(it, true, true) end)` |
| `DetachEntityFromCargobob` | `(entity, entity)` |  |
| `DetachVehicleFromAnyCargobob` | `(entity) -> yes/no` |  |
| `DetachVehicleFromTowTruck` | `(entity, entity)` |  |
| `DetachVehicleFromTrailer` | `(entity)` |  |
| `DetachVolumeFromEntity` | `(whole or name = 0, entity)` |  |
| `DetectPlayerShotNearPed` | `(entity, whole or name = 0) -> yes/no` |  |
| `DisableAllControlActions` | `(whole or name = 0)` |  |
| `DisableAmbientRoadPopulation` | `(yes/no = 0, yes/no = 0)` |  |
| `DisableCinematicSlowMoThisUpdate` | `(entity) -> yes/no` |  |
| `DisableCompositeShotgunDecals` | `(yes/no = 0)` |  |
| `DisableControlAction` | `(whole, hash, yes/no = 1)` |  |
| `DisableDownwashPtfx` | `(yes/no = 0)` |  |
| `DisableEntitymask` | `()` |  |
| `DisableFarArtificialLights` | `(yes/no = 0)` |  |
| `DisableIdleCamera` |  |  |
| `DisableInWaterPtfx` | `(yes/no = 0)` |  |
| `DisableInterior` | `(whole or name = 0, whole or name = 0)` |  |
| `DisableInteriorProp` |  |  |
| `DisablePedHeatscaleOverride` | `(entity)` |  |
| `DisablePedInjuredOnGroundBehaviour` | `(entity)` |  |
| `DisablePedPainAudio` | `(entity, yes/no = 0)` |  |
| `DisablePlayerInteractiveFocusPreset` | `(player, whole or name = 0)` |  |
| `DisableRawKeyThisFrame` |  |  |
| `DisableRegionVfx` | `(yes/no = 0)` |  |
| `DisplayHelpTextFromStringLabel` |  |  |
| `DisplayHelpTextThisFrame` |  |  |
| `DisplayHud` |  |  |
| `DisplayRadar` |  |  |
| `DistantCopCarSirens` | `(yes/no = 0)` |  |
| `DoScreenFadeIn` |  | `test.later(function() DoScreenFadeIn(0) end)` |
| `DoScreenFadeOut` |  | `turns(test, 3000, function() DoScreenFadeOut(1000) end, function() DoScreenFadeIn(1000) end)` |
| `DoesAnimDictExist` | `(hash) -> yes/no` |  |
| `DoesBlipExist` | `(whole) -> yes/no` |  |
| `DoesBlipHaveGpsRoute` |  |  |
| `DoesCamExist` | `(whole) -> yes/no` |  |
| `DoesColshapeExist` |  |  |
| `DoesContextExistForThisPed` | `(entity, hash = 0, yes/no = 0) -> yes/no` |  |
| `DoesEntityBelongToThisScript` | `(entity) -> yes/no` |  |
| `DoesEntityExist` | `(entity) -> yes/no` |  |
| `DoesEntityHaveDrawable` | `(entity) -> yes/no` |  |
| `DoesEntityHavePhysics` | `(entity) -> yes/no` |  |
| `DoesGroupExist` | `(entity) -> yes/no` |  |
| `DoesItemHaveValidBase` | `(whole or name = 0) -> yes/no` |  |
| `DoesLatestBriefStringExist` | `(whole or name = 0) -> yes/no` |  |
| `DoesNavmeshBlockingObjectExist` | `(whole or name = 0) -> yes/no` |  |
| `DoesParticleFxLoopedExist` | `(whole or name = 0) -> yes/no` |  |
| `DoesPickupExist` | `(entity) -> yes/no` |  |
| `DoesPickupObjectExist` | `(entity) -> yes/no` |  |
| `DoesPlayerOwnSku` |  |  |
| `DoesPlayerOwnSkuExt` |  |  |
| `DoesPlayerVehHaveRadio` | `() -> yes/no` |  |
| `DoesPopMultiplierAreaExist` |  |  |
| `DoesPopMultiplierSphereExist` |  |  |
| `DoesScenarioGroupExistHash` | `(hash = 0) -> yes/no` |  |
| `DoesScenarioPointExist` | `(scenario point) -> yes/no` |  |
| `DoesScriptExist` | `(whole or name = 0) -> yes/no` |  |
| `DoesScriptWithNameHashExist` | `(hash = 0) -> yes/no` |  |
| `DoesScriptedCoverPointExistAtCoords` | `(entity, entity, yes/no = 0, yes/no = 0) -> yes/no` |  |
| `DoesTextBlockExist` | `(whole or name = 0) -> yes/no` |  |
| `DoesTextLabelExist` | `(whole or name = 0) -> yes/no` |  |
| `DoesThreadOwnThisEntity` | `(entity) -> yes/no` |  |
| `DoesVehicleHaveCrewEmblem` | `(entity, anything = 0) -> yes/no` |  |
| `DoesVehicleHaveRoof` | `(entity) -> yes/no` |  |
| `DoesVehicleHaveStuckVehicleCheck` | `(entity) -> yes/no` |  |
| `DoesVehicleHaveWeapons` | `(entity) -> yes/no` |  |
| `DoesVolumeExist` | `(whole or name = 0) -> yes/no` |  |
| `DoorSystemFindExistingDoor` |  |  |
| `DoorSystemGetDoorState` |  |  |
| `DoorSystemSetDoorState` |  |  |
| `DoorSystemSetOpenRatio` |  |  |
| `DrawBinkMovie` | `(whole or name = 0, number = 0, number = 0, number = 0, number = 0, number = 0, whole or name = 0, whole or name = 0, whole or name = 0, whole or name = 0)` |  |
| `DrawBox` |  | `frames(test, function() DrawBox(at.x - 0.5, at.y - 0.5, at.z - 0.9, at.x + 0.5, at.y + 0.5, at.z + 0.1, 40, 110, 255, 120) end)` |
| `DrawLightWithRange` | `(x, y, z = 0, whole or name = 0, whole or name = 0, whole or name = 0, number = 0, number = 0)` | `frames(test, function() DrawLightWithRange(at.x, at.y, at.z, 255, 0, 0, 6.0, 10.0) end)` |
| `DrawLine` |  | `DrawLine(from.x, from.y, from.z - 0.8, to.x, to.y, to.z - 0.8, 255, 0, 0, 255)` |
| `DrawMarker` |  |  |
| `DrawMarker_2` |  |  |
| `DrawNotification` |  |  |
| `DrawNotificationWithButton` |  |  |
| `DrawPoly` |  |  |
| `DrawRect` |  | `if seen then DrawRect(x, y, 0.01, 0.018, 220, 20, 20, 255) end` |
| `DrawSphere` |  |  |
| `DrawSubtitleTimed` |  |  |
| `DrawText` |  | `DrawText(0.05, 0.47)` |
| `DrawVimpPlate` |  |  |
| `DrawVimpRect` |  |  |
| `DrawVimpText` |  |  |
| `DropAmbientProp` | `(entity)` |  |
| `DuplicateFunctionReference` |  |  |
| `EnableAllControlActions` |  |  |
| `EnableAmbientRoadPopulation` | `()` |  |
| `EnableControlAction` | `(whole, hash)` |  |
| `EnableDispatchLaw2` | `(player, yes/no = 0)` |  |
| `EnableEnhancedHostSupport` |  |  |
| `EnableEntitymask` | `()` |  |
| `EnableInteriorProp` |  |  |
| `EnableMovieSubtitles` | `(yes/no = 0)` |  |
| `EnableProcobjCreation` | `()` |  |
| `EnableStallWarningSounds` | `(entity, yes/no = 0)` |  |
| `EnableSwitchPauseBeforeDescent` | `()` |  |
| `EndFindKvp` |  |  |
| `EndFindObject` |  |  |
| `EndFindPed` |  |  |
| `EndFindPickup` |  |  |
| `EndFindVehicle` |  |  |
| `EndPetrolTrailDecals` | `()` |  |
| `EndSkidmarkDecals` | `()` |  |
| `EndTextCommandDisplayHelp` |  | `EndTextCommandDisplayHelp(0, false, true, 5000)` |
| `EndTextCommandDisplayText` |  |  |
| `EndTextCommandGetNumberOfLinesForString` |  |  |
| `EndTextCommandGetScreenWidthOfDisplayText` |  |  |
| `EndTextCommandGetWidth` |  |  |
| `EndTextCommandLineCount` |  |  |
| `EndTextCommandPrint` |  |  |
| `EndTextCommandSetBlipName` |  |  |
| `EndTextCommandThefeedPostMessagetext` |  |  |
| `EndTextCommandThefeedPostTicker` |  | `EndTextCommandThefeedPostTicker(false, true)` |
| `EndTextCommandThefeedPostTickerForced` |  |  |
| `EndTextCommandThefeedPostTickerWithTokens` |  |  |
| `EnsureEntityStateBag` |  |  |
| `Entity` |  |  |
| `EvaluatePedCarriableStruggleAvailable` | `(entity) -> yes/no` |  |
| `EventFlushAllEventTrackers` | `(entity)` |  |
| `EventGetSourceEntityFromEvent` | `(entity, hash = 0, whole or name = 0, whole or name = 0) -> entity` |  |
| `EventGetTimeSinceEvent` | `(entity, hash = 0, whole or name = 0, whole or name = 0) -> whole` |  |
| `EventsUiIsPending` | `(hash = 0) -> yes/no` |  |
| `EventsUiPopMessage` | `(hash = 0)` |  |
| `ExecuteCommand` |  |  |
| `ExplodePedHead` | `(entity, hash = 0)` |  |
| `ExplodeProjectiles` | `(entity, hash = 0)` |  |
| `ExplodeVehicle` | `(entity, anything = 0, yes/no = 0, entity = 0)` |  |
| `FakeSetPedLocoInjured` | `(entity, yes/no = 0, number = 0)` |  |
| `FindAllAttachedCarriableEntities` | `(entity, whole or name = 0)` |  |
| `FindEntityLootingPed` | `(entity) -> entity` |  |
| `FindFirstObject` |  |  |
| `FindFirstPed` |  |  |
| `FindFirstPickup` |  |  |
| `FindFirstVehicle` |  |  |
| `FindKvp` |  |  |
| `FindNextObject` |  |  |
| `FindNextPed` |  |  |
| `FindNextPickup` |  |  |
| `FindNextVehicle` |  |  |
| `FindScenarioOfTypeHash` | `(x, y, z = 0, hash = 0, number = 0, yes/no = 0, yes/no = 0) -> entity` |  |
| `FixObjectFragment` | `(entity)` |  |
| `FlagServerAsPrivate` |  |  |
| `FlushResourceKvp` |  |  |
| `ForceAllHeadingValuesToAlign` | `(entity)` |  |
| `ForceDespawnPerschar` | `(entity)` |  |
| `ForceEntityAiAndAnimationUpdate` | `(entity, yes/no = 0)` |  |
| `ForceExposureReadback` | `(whole or name = 0)` |  |
| `ForceInstantLegIkSetup` | `(entity)` |  |
| `ForceLawOnLocalPlayerImmediately` | `(player, whole or name = 0, hash = 0) -> whole` |  |
| `ForceLightningFlash` | `()` |  |
| `ForceLightningFlashAtCoords` | `(x, y, z = 0)` |  |
| `ForceParticleFxInVehicleInterior` | `(whole or name = 0, yes/no = 0)` |  |
| `ForcePedAiAndAnimationUpdate` | `(entity, yes/no = 0, yes/no = 0)` |  |
| `ForcePedDeath` | `(entity, entity = 0, hash = 0)` |  |
| `ForcePedMotionState` | `(entity, hash = 0, anything = 0, whole or name = 0, yes/no = 0) -> yes/no` |  |
| `ForcePedToOpenParachute` | `(entity)` |  |
| `ForceRoomForEntity` | `(entity, whole or name = 0, anything = 0)` |  |
| `ForceSpawnPerschar` | `(entity) -> entity` |  |
| `FormatStackTrace` |  |  |
| `FreezeEntityPosition` | `(entity, yes/no)` | `FreezeEntityPosition(it, true)` |
| `FreezeMicrophone` | `()` |  |
| `FreezeRadioStation` | `(whole or name = 0)` |  |
| `GetAccuracyAgainstLocalPlayerModifier` | `(entity) -> number` |  |
| `GetActivePlayers` |  |  |
| `GetActiveScreenResolution` |  |  |
| `GetActiveVehicleMissionType` | `(entity) -> hash` |  |
| `GetActualScreenResolution` |  |  |
| `GetAmmoInPedWeapon` |  |  |
| `GetAmmoRecommendedTypeForWeapon` | `(hash = 0) -> hash` |  |
| `GetAngleBetween2dVectors` | `(number = 0, number = 0, number = 0, number = 0) -> degrees` |  |
| `GetAngleBetween_2dVectors` |  |  |
| `GetAnimalTuningBoolParam` | `(entity, whole or name = 0) -> yes/no` |  |
| `GetApproxFloorForPoint` | `(number = 0, number = 0) -> number` |  |
| `GetApproxHeightForPoint` | `(number = 0, number = 0) -> number` |  |
| `GetAspectRatio` | `() -> number` |  |
| `GetAttributeRank` | `(entity, whole or name = 0) -> whole` |  |
| `GetBestPedWeapon` | `(entity, yes/no = 0, yes/no = 0) -> hash` |  |
| `GetBestPedWeaponInGroup` | `(entity, hash = 0, yes/no = 0, yes/no = 0) -> hash` |  |
| `GetBlipColour` |  |  |
| `GetBlipCoords` | `(whole or name = 0) -> vector3` |  |
| `GetBlipFromEntity` | `(entity, hash = 0) -> whole` |  |
| `GetBlipInfoIdCoord` |  |  |
| `GetBlipSprite` |  |  |
| `GetBlockingOfNonTemporaryEvents` | `(entity) -> yes/no` |  |
| `GetBreakableVehicleLockObject` | `(entity, whole or name = 0) -> entity` |  |
| `GetCamCoord` | `(whole) -> vector3` |  |
| `GetCamFarClip` | `(whole or name = 0) -> number` |  |
| `GetCamFov` | `(whole) -> number` |  |
| `GetCamRot` | `(whole, whole = 2) -> vector3 in degrees` |  |
| `GetCamSplineNodeIndex` | `(whole or name = 0) -> whole` |  |
| `GetCarriableEntityState` | `(entity) -> hash` |  |
| `GetCarriableFromEntity` | `(whole or name = 0, whole or name = 0) -> yes/no` |  |
| `GetCarrierAsHuman` | `(entity) -> entity` |  |
| `GetCarrierAsMount` | `(entity) -> entity` |  |
| `GetCarrierAsPed` | `(entity) -> entity` |  |
| `GetCgoffset` | `(entity) -> vector3` |  |
| `GetCityDensity` | `() -> number` |  |
| `GetClockDayOfMonth` | `() -> whole` |  |
| `GetClockDayOfWeek` | `() -> whole` |  |
| `GetClockHours` | `() -> whole` |  |
| `GetClockMinutes` | `() -> whole` |  |
| `GetClockMonth` | `() -> whole` |  |
| `GetClockSeconds` | `() -> whole` |  |
| `GetClockYear` | `() -> whole` |  |
| `GetClosestObjectOfType` |  |  |
| `GetClosestPointOnLine` | `(x, y, z = 0, x, y, z = 0, x, y, z = 0, yes/no = 0) -> vector3` |  |
| `GetClosestVehicle` | `(x, y, z, number, model = 0, whole = 71) -> entity` |  |
| `GetClosestVehicleNode` |  |  |
| `GetClosestVehicleNodeWithHeading` |  |  |
| `GetCloudTimeAsInt` | `() -> hash` |  |
| `GetCollisionIntensity` | `(entity) -> number` |  |
| `GetCollisionNormalOfLastHitForEntity` | `(entity) -> vector3` |  |
| `GetColshapeCircleData` |  |  |
| `GetColshapeCuboidData` |  |  |
| `GetColshapeCylinderData` |  |  |
| `GetColshapePolygonData` |  |  |
| `GetColshapeRectangleData` |  |  |
| `GetColshapeSphereData` |  |  |
| `GetCombatFloat` | `(entity, whole or name = 0) -> number` |  |
| `GetControlHowLongAgo` | `(whole or name = 0) -> whole` |  |
| `GetControlInstructionalButton` |  |  |
| `GetControlNormal` | `(whole, hash) -> number` |  |
| `GetControlUnboundNormal` | `(whole, hash) -> number` |  |
| `GetControlValue` | `(whole, hash) -> whole` |  |
| `GetConvar` |  |  |
| `GetConvarBool` |  |  |
| `GetConvarFloat` |  |  |
| `GetConvarInt` |  |  |
| `GetConvertibleRoofState` | `(entity) -> hash` |  |
| `GetCrimeDispatchTypeForPlayer` | `(player, whole or name = 0, yes/no = 0) -> hash` |  |
| `GetCurrentLanguage` |  |  |
| `GetCurrentNumberOfLocalPhotos` | `() -> whole` |  |
| `GetCurrentPedWeapon` | `(entity) -> yes/no, hash` |  |
| `GetCurrentPedWeaponAmmoType` | `(entity, entity) -> hash` |  |
| `GetCurrentPedWeaponEntityIndex` | `(entity, whole or name = 0) -> entity` |  |
| `GetCurrentResourceName` |  |  |
| `GetCurrentScriptedConversationLine` | `(whole or name = 0) -> whole` |  |
| `GetCurrentServerEndpoint` |  |  |
| `GetCurrentTargetForPed` | `(entity) -> entity` |  |
| `GetDefaultItemSlotInfo` | `(whole or name = 0, hash = 0, hash = 0) -> hash` |  |
| `GetDefaultScriptRendertargetRenderId` | `() -> whole` |  |
| `GetDefaultUnarmedWeaponHash` | `(entity) -> hash` |  |
| `GetDisabledControlNormal` |  |  |
| `GetDisabledControlUnboundNormal` |  |  |
| `GetDistanceBetweenCoords` |  |  |
| `GetDistanceEntityToCoord` | `(entity, x, y, z = 0, number = 0) -> number` |  |
| `GetDriverOfVehicle` | `(entity) -> entity` |  |
| `GetDriverSeatIndex` | `(entity) -> whole` |  |
| `GetDuiHandle` |  |  |
| `GetEntitiesInRadius` |  |  |
| `GetEntitiesInVolume` | `(whole or name = 0, whole or name = 0, whole or name = 0) -> whole` |  |
| `GetEntitiesNearPoint` | `(x, y, z = 0, number = 0, whole or name = 0, whole or name = 0) -> whole` |  |
| `GetEntityAlbedo` | `(whole or name = 0, whole or name = 0, whole or name = 0) -> whole` |  |
| `GetEntityAlpha` | `(entity) -> whole` |  |
| `GetEntityAnimCurrentTime` | `(entity, whole or name = 0, whole or name = 0) -> number` |  |
| `GetEntityAttachedTo` | `(entity) -> entity` |  |
| `GetEntityAttachedToCargobob` | `(entity) -> entity` |  |
| `GetEntityAttachedToTowTruck` | `(entity) -> entity` |  |
| `GetEntityBoneIndexByName` | `(entity, hash) -> whole` |  |
| `GetEntityCanBeDamaged` | `(entity) -> yes/no` |  |
| `GetEntityCollisionDisabled` | `(entity) -> yes/no` |  |
| `GetEntityCoords` | `(entity, yes/no = 1) -> vector3` |  |
| `GetEntityForwardVector` | `(entity) -> vector3` |  |
| `GetEntityForwardVectorYx` | `(x, y, z = 0) -> vector3` |  |
| `GetEntityForwardX` |  |  |
| `GetEntityForwardY` |  |  |
| `GetEntityFromItem` | `(whole or name = 0) -> entity` |  |
| `GetEntityFromStateBagName` |  |  |
| `GetEntityHandleFromStateBagName` |  |  |
| `GetEntityHeading` | `(entity) -> heading` | `local at, turn = GetEntityCoords(it), GetEntityHeading(it)` |
| `GetEntityHealth` | `(entity) -> whole` |  |
| `GetEntityHeight` | `(entity, x, y, z = 0, yes/no = 0, yes/no = 0) -> number` |  |
| `GetEntityHeightAboveGround` | `(entity, yes/no = 0) -> number` |  |
| `GetEntityLabelHash` | `(entity) -> whole` |  |
| `GetEntityLodDist` | `(entity) -> whole` |  |
| `GetEntityMatrix` |  |  |
| `GetEntityMaxHealth` | `(entity) -> whole` |  |
| `GetEntityModel` | `(entity) -> model` |  |
| `GetEntityPitch` |  |  |
| `GetEntityPlayerIsFreeAimingAt` | `(player) -> yes/no, entity` |  |
| `GetEntityPopulationType` | `(entity) -> whole` |  |
| `GetEntityProofs` | `(entity) -> hash` |  |
| `GetEntityRoll` |  |  |
| `GetEntityRotation` | `(entity, whole = 2) -> vector3 in degrees` |  |
| `GetEntityRotationVelocity` | `(entity) -> vector3` |  |
| `GetEntityScript` | `(entity) -> hash` |  |
| `GetEntitySpeed` | `(entity) -> number` | `return ('%.0f km/h'):format(GetEntitySpeed(it ~= 0 and it or me()) * 3.6)` |
| `GetEntitySpeedVector` | `(entity, yes/no = 0) -> vector3` |  |
| `GetEntityStateBagNameFromHandle` |  |  |
| `GetEntitySubmergedLevel` | `(entity) -> number` |  |
| `GetEntityType` | `(entity) -> whole` |  |
| `GetEntityUprightValue` | `(entity) -> number` |  |
| `GetEntityVelocity` | `(entity) -> vector3` |  |
| `GetEventExists` | `(whole or name = 0, yes/no = 0) -> number` |  |
| `GetFinalRenderedCamCoord` | `() -> vector3` |  |
| `GetFinalRenderedCamFarClip` | `() -> number` |  |
| `GetFinalRenderedCamFov` | `() -> number` |  |
| `GetFinalRenderedCamNearClip` | `() -> number` |  |
| `GetFinalRenderedCamRot` | `(whole = 2) -> vector3 in degrees` |  |
| `GetFirstBlipInfoId` |  |  |
| `GetFirstEntityPedIsCarrying` | `(entity) -> entity` |  |
| `GetFrameCount` | `() -> whole` |  |
| `GetFrameTime` | `() -> number` |  |
| `GetGameBuildNumber` |  |  |
| `GetGameName` |  |  |
| `GetGamePool` |  |  |
| `GetGameTimer` | `() -> whole` |  |
| `GetGameTimerNonScaledClipped` | `() -> whole` |  |
| `GetGamepadAxes` |  |  |
| `GetGameplayCamCoord` | `() -> vector3` |  |
| `GetGameplayCamFov` | `() -> number` |  |
| `GetGameplayCamRelativeHeading` | `() -> degrees` |  |
| `GetGameplayCamRelativePitch` | `() -> degrees` |  |
| `GetGameplayCamRot` | `(whole = 2) -> vector3 in degrees` |  |
| `GetGpsBlipRouteFound` | `() -> yes/no` |  |
| `GetGpsBlipRouteLength` | `() -> whole` |  |
| `GetGroundZAndNormalFor3dCoord` | `(x, y, z) -> yes/no, number, vector3` |  |
| `GetGroundZAndNormalFor_3dCoord` | `(x, y, z) -> yes/no, number, vector3` |  |
| `GetGroundZFor3dCoord` |  |  |
| `GetGroundZFor_3dCoord` | `(x, y, z) -> yes/no, number` | `local found, z = GetGroundZFor_3dCoord(at.x, at.y, at.z, false)` |
| `GetGroupFormation` | `(entity) -> whole` |  |
| `GetHasPlayerDiscoveredCharacterNameSp` | `(whole or name = 0, whole or name = 0, hash = 0) -> yes/no` |  |
| `GetHashKey` |  |  |
| `GetHashOfThisScriptName` | `() -> hash` |  |
| `GetHashOfThread` | `(whole or name = 0) -> hash` |  |
| `GetHeadingFromVector2d` | `(number = 0, number = 0) -> heading` |  |
| `GetHeadingFromVector_2d` |  |  |
| `GetHeadingOfEntityBone` | `(entity, whole or name = 0, yes/no = 0, whole or name = 0) -> vector3` |  |
| `GetHeliMainRotorHealth` | `(entity) -> number` |  |
| `GetHoldToReelSettingEnabled` | `() -> whole` |  |
| `GetHostId` |  |  |
| `GetIdOfThisThread` | `() -> whole` |  |
| `GetIdealPlayerSwitchType` | `(x, y, z = 0, x, y, z = 0) -> hash` |  |
| `GetIndexedItemInItemset` | `(whole or name = 0, whole or name = 0) -> whole` |  |
| `GetInstanceId` |  |  |
| `GetInteriorAtCoords` | `(x, y, z) -> whole` |  |
| `GetInteriorFromCollision` | `(x, y, z = 0) -> whole` |  |
| `GetInteriorFromEntity` | `(entity) -> whole` |  |
| `GetInteriorFromPrimaryView` | `() -> whole` |  |
| `GetInvokingResource` |  |  |
| `GetIsAnimal` | `(entity) -> yes/no` |  |
| `GetIsBird` | `(entity) -> yes/no` |  |
| `GetIsBoatCapsized` | `(entity) -> yes/no` |  |
| `GetIsCarriableEntity` | `(entity) -> yes/no` |  |
| `GetIsDoorValid` |  |  |
| `GetIsInitialLoadingScreenActive` | `() -> yes/no` |  |
| `GetIsLeftVehicleHeadlightDamaged` | `(entity) -> yes/no` |  |
| `GetIsLoadingScreenActive` | `() -> yes/no` |  |
| `GetIsPedAimingInTheAir` | `(entity) -> yes/no` |  |
| `GetIsPedInDisputeWithPed` | `(entity, entity) -> yes/no` |  |
| `GetIsPedRespondingToNegativeInteraction` | `(entity, entity) -> yes/no` |  |
| `GetIsPedRespondingToPositiveInteraction` | `(entity, entity) -> yes/no` |  |
| `GetIsPredator` | `(entity) -> yes/no` |  |
| `GetIsRightVehicleHeadlightDamaged` | `(entity) -> yes/no` |  |
| `GetIsTaskActive` | `(entity, whole) -> yes/no` |  |
| `GetIsVehicleEngineRunning` | `(entity) -> yes/no` |  |
| `GetIsVehiclePrimaryColourCustom` |  |  |
| `GetIsVehicleSecondaryColourCustom` |  |  |
| `GetIsWaypointRecordingLoaded` | `(whole or name = 0) -> yes/no` |  |
| `GetItemInteractionEntityFromPed` | `(entity, hash = 0) -> entity` |  |
| `GetItemInteractionItemId` | `(entity, yes/no = 0) -> hash` |  |
| `GetItemInteractionPromptProgress` | `(entity, yes/no = 0) -> whole` |  |
| `GetItemInteractionState` | `(entity) -> hash` |  |
| `GetItemSlotMaxCount` | `(whole or name = 0, hash = 0, hash = 0) -> whole` |  |
| `GetItemType` | `(whole or name = 0) -> hash` |  |
| `GetItemsetSize` | `(whole or name = 0) -> whole` |  |
| `GetJackTarget` | `(entity) -> entity` |  |
| `GetKeyForEntityInRoom` | `(entity) -> hash` |  |
| `GetLabelText` |  |  |
| `GetLandingGearState` | `(entity) -> whole` |  |
| `GetLastDrivenVehicle` | `() -> entity` |  |
| `GetLastEntityToDamageEntity` | `(entity) -> entity` |  |
| `GetLastPedInVehicleSeat` | `(entity, whole or name = 0) -> entity` |  |
| `GetLastPlayedSpeechForPed` | `(entity) -> hash` |  |
| `GetLocalPlayerAimState` | `() -> whole` |  |
| `GetLocalPlayerGamepadAimState` | `() -> whole` |  |
| `GetLocalTime` |  |  |
| `GetLootingPickupTargetEntity` | `(entity) -> entity` |  |
| `GetMaxAmmoInClip` | `(entity, hash) -> whole` |  |
| `GetMaxWantedLevel` | `() -> whole` |  |
| `GetMeleeTargetForPed` | `(entity) -> entity` |  |
| `GetMillisecondsPerGameMinute` | `() -> whole` |  |
| `GetMobilePhoneModelForPed` | `(entity) -> model` |  |
| `GetMobilePhoneStateForPed` | `(entity) -> whole` |  |
| `GetModelDimensions` | `(model) -> vector3, vector3` |  |
| `GetModelKey` |  |  |
| `GetMusicPlaytime` | `() -> whole` |  |
| `GetNavmeshRouteResult` | `(entity) -> hash` |  |
| `GetNearestPlayerToEntity` |  |  |
| `GetNetworkTime` | `() -> whole` |  |
| `GetNetworkTimeAccurate` | `() -> whole` |  |
| `GetNextWeatherTypeHashName` | `() -> hash` |  |
| `GetNthClosestVehicleNode` |  |  |
| `GetNthClosestVehicleNodeFavourDirection` |  |  |
| `GetNthClosestVehicleNodeId` |  |  |
| `GetNthClosestVehicleNodeWithHeading` |  |  |
| `GetNuiCursorPosition` |  |  |
| `GetNumAvailableVehicleSeats` | `(entity, yes/no = 0) -> whole` |  |
| `GetNumCarsFromTrainConfig` | `(hash = 0) -> hash` |  |
| `GetNumFreeSlotsInPedPool` | `() -> hash` |  |
| `GetNumModelsInPopulationSet` | `(hash = 0) -> hash` |  |
| `GetNumPlayerTokens` |  |  |
| `GetNumReservedAmbientPedsDesired` | `() -> hash` |  |
| `GetNumReservedAmbientPedsReady` | `() -> hash` |  |
| `GetNumResourceMetadata` |  |  |
| `GetNumResources` |  |  |
| `GetNumUnlockedRadioStations` | `() -> whole` |  |
| `GetNumVehicleMods` |  |  |
| `GetNumberOfBulletsImpactedEntity` | `(entity, yes/no = 0, yes/no = 0) -> whole` |  |
| `GetNumberOfFiresInRange` | `(x, y, z = 0, number = 0) -> whole` |  |
| `GetNumberOfPedDrawableVariations` |  | `local many, number = GetNumberOfPedDrawableVariations(me(), 4), 0` |
| `GetNumberOfPedPropDrawableVariations` |  | `local many, number = GetNumberOfPedPropDrawableVariations(me(), 0), -1` |
| `GetNumberOfPedPropTextureVariations` |  |  |
| `GetNumberOfPedTextureVariations` |  |  |
| `GetNumberOfPlayers` |  |  |
| `GetNumberOfStreamingRequests` | `() -> hash` |  |
| `GetNumberOfVehicleColours` | `(entity) -> whole` |  |
| `GetNumberOfVehicleDoors` | `(entity) -> whole` |  |
| `GetObjectFragmentDamageHealth` | `(entity, yes/no = 0, yes/no = 0) -> number` |  |
| `GetObjectFromIndexedItem` | `(whole or name = 0) -> entity` |  |
| `GetObjectOffsetFromCoords` |  |  |
| `GetObjectTintIndex` | `(entity) -> whole` |  |
| `GetOffsetFromCoordAndHeadingInWorldCoords` | `(x, y, z = 0, heading = 0, x, y, z = 0) -> vector3` |  |
| `GetOffsetFromEntityGivenWorldCoords` | `(entity, x, y, z) -> vector3` |  |
| `GetOffsetFromEntityInWorldCoords` | `(entity, x, y, z) -> vector3` |  |
| `GetOptimalCarryConfig` | `(entity, whole or name = 0) -> hash` |  |
| `GetPedAccuracy` | `(entity) -> whole` |  |
| `GetPedAmmoByType` | `(entity, hash) -> whole` |  |
| `GetPedAmmoTypeFromWeapon` | `(entity, hash) -> hash` |  |
| `GetPedArmour` | `(entity) -> whole` |  |
| `GetPedAsGroupLeader` | `(entity) -> entity` |  |
| `GetPedAsGroupMember` | `(entity, whole or name = 0) -> entity` |  |
| `GetPedAttitude` | `(entity, whole or name = 0) -> yes/no` |  |
| `GetPedBlackboardBool` | `(entity, whole or name = 0) -> yes/no` |  |
| `GetPedBlackboardFloat` | `(entity, whole or name = 0) -> number` |  |
| `GetPedBlackboardScriptBool` | `(entity, whole or name = 0) -> yes/no` |  |
| `GetPedBlackboardScriptFloat` | `(entity, whole or name = 0) -> number` |  |
| `GetPedBlackboardScriptInt` | `(entity, whole or name = 0) -> whole` |  |
| `GetPedBoneCoords` | `(entity, whole, x, y, z = 0) -> vector3` |  |
| `GetPedBoneIndex` | `(entity, whole) -> whole` |  |
| `GetPedBrawlingStyle` | `(entity) -> hash` |  |
| `GetPedCauseOfDeath` | `(entity) -> hash` |  |
| `GetPedCombatAttribute` | `(entity, whole or name = 0) -> yes/no` |  |
| `GetPedCombatMovement` | `(entity) -> whole` |  |
| `GetPedCombatRange` | `(entity) -> whole` |  |
| `GetPedConfigFlag` | `(entity, whole or name = 0) -> yes/no` |  |
| `GetPedCrouchMovement` | `(entity, entity) -> whole` |  |
| `GetPedCurrentHeldWeapon` | `(entity) -> hash` |  |
| `GetPedDamageCleanliness` | `(entity) -> whole` |  |
| `GetPedDefensiveAreaPosition` | `(entity, yes/no = 0) -> vector3` |  |
| `GetPedDefensiveVolume` | `(entity, yes/no = 0) -> whole` |  |
| `GetPedDesiredMoveBlendRatio` | `(entity) -> number` |  |
| `GetPedDrawableVariation` |  |  |
| `GetPedDrunkness` | `(entity) -> number` |  |
| `GetPedFromIndexedItem` | `(whole or name = 0) -> entity` |  |
| `GetPedGrappleState` | `(entity) -> whole` |  |
| `GetPedGrappleStyle` | `(entity) -> hash` |  |
| `GetPedGrappler` | `(entity) -> entity` |  |
| `GetPedGroupIndex` | `(entity) -> entity` |  |
| `GetPedHasInteractedWithPlayer` | `(entity, whole or name = 0, whole or name = 0, whole or name = 0) -> yes/no` |  |
| `GetPedHasSimplePlayerMemoryChanged` | `(entity, whole or name = 0, whole or name = 0) -> yes/no` |  |
| `GetPedHeight` | `(entity) -> number` |  |
| `GetPedInTransportSeat` | `(entity, whole or name = 0) -> entity` |  |
| `GetPedInVehicleSeat` | `(entity, whole) -> entity` |  |
| `GetPedIndexFromEntityIndex` | `(entity) -> entity` |  |
| `GetPedInteractionPersonality` | `(entity) -> hash` |  |
| `GetPedIsBeingGrappled` | `(entity) -> yes/no` |  |
| `GetPedIsDoingCombatRoll` | `(entity) -> yes/no` |  |
| `GetPedIsGrappling` | `(entity) -> yes/no` |  |
| `GetPedLastDamageBone` | `(entity) -> yes/no, whole` |  |
| `GetPedLastDroppedHat` | `(entity) -> entity` |  |
| `GetPedLastWeaponImpactCoord` | `(entity, whole or name = 0) -> yes/no` |  |
| `GetPedMaxHealth` | `(entity) -> whole` |  |
| `GetPedMaxStamina` | `(entity) -> number` |  |
| `GetPedMoney` | `(entity) -> whole` |  |
| `GetPedPaletteVariation` |  |  |
| `GetPedParachuteState` | `(entity) -> whole` |  |
| `GetPedPropIndex` |  |  |
| `GetPedPropTextureIndex` |  |  |
| `GetPedQuality` | `(entity) -> hash` |  |
| `GetPedRegisterProp` | `(entity, whole or name = 0, yes/no = 0) -> entity` |  |
| `GetPedRelationshipGroupDefaultHash` | `(entity) -> hash` |  |
| `GetPedRelationshipGroupHash` | `(entity) -> hash` |  |
| `GetPedSeeingRange` | `(entity) -> number` |  |
| `GetPedSourceOfDeath` | `(entity) -> entity` |  |
| `GetPedStamina` | `(entity) -> number` |  |
| `GetPedTextureVariation` |  |  |
| `GetPedTimeOfDeath` | `(entity) -> whole` |  |
| `GetPedToPlayerWeaponDamageModifier` | `(entity) -> number` |  |
| `GetPedToPlayerWeaponDamageModifierF51d` | `(entity) -> number` |  |
| `GetPedUsingScenarioPoint` | `(scenario point) -> entity` |  |
| `GetPedWaypointProgress` | `(entity) -> whole` |  |
| `GetPedsJacker` | `(entity) -> entity` |  |
| `GetPerscharIndexFromPedIndex` | `(entity) -> entity` |  |
| `GetPerscharOutfit` | `(hash = 0) -> hash` |  |
| `GetPerscharPedIndex` | `(entity) -> entity` |  |
| `GetPickupObject` | `(entity) -> entity` |  |
| `GetPinnedMapEntity` | `(whole or name = 0) -> entity` |  |
| `GetPlayerFromServerId` |  |  |
| `GetPlayerFromStateBagName` |  |  |
| `GetPlayerIndex` | `() -> whole` |  |
| `GetPlayerLanguage` |  |  |
| `GetPlayerModelChangeState` |  |  |
| `GetPlayerName` |  |  |
| `GetPlayerOutfit` |  |  |
| `GetPlayerOutfitNow` |  |  |
| `GetPlayerPed` | `(whole or name = 0) -> entity` |  |
| `GetPlayerRadioStationIndex` | `() -> whole` |  |
| `GetPlayerServerId` |  |  |
| `GetPlayerShortSwitchState` | `() -> whole` |  |
| `GetPlayerSprintStaminaRemaining` |  |  |
| `GetPlayerSwitchState` | `() -> whole` |  |
| `GetPlayerSwitchType` | `() -> whole` |  |
| `GetPlayerToken` |  |  |
| `GetPlayerTokens` |  |  |
| `GetPlayerWantedLevel` | `(player) -> whole` |  |
| `GetPlayersLastVehicle` | `() -> entity` |  |
| `GetPointOnRoadSide` | `(x, y, z, whole = -1) -> yes/no, vector3` |  |
| `GetPositionBySideOfRoad` | `(x, y, z, whole = -1) -> yes/no, vector3` |  |
| `GetPosixTime` |  |  |
| `GetPrevWeatherTypeHashName` | `() -> hash` |  |
| `GetRainLevel` | `() -> number` |  |
| `GetRandomFloatInRange` |  |  |
| `GetRandomIntInRange` |  |  |
| `GetRandomPedAtCoord` |  |  |
| `GetRandomVehicleInSphere` |  |  |
| `GetRandomVehicleNode` |  |  |
| `GetRatioOfClosestPointOnLine` | `(x, y, z = 0, x, y, z = 0, x, y, z = 0, yes/no = 0) -> number` |  |
| `GetRaycastResult` |  |  |
| `GetRealWorldTime` | `() -> hash` |  |
| `GetRegisteredCommands` |  |  |
| `GetRelationshipBetweenPeds` | `(entity, entity) -> hash` |  |
| `GetRenderTargetHashOfEntity` | `(entity, whole = 0) -> hash` |  |
| `GetRenderedCharacterHeight` |  |  |
| `GetRenderingCam` |  |  |
| `GetResourceByFindIndex` |  |  |
| `GetResourceKvpFloat` |  |  |
| `GetResourceKvpInt` |  |  |
| `GetResourceKvpString` |  |  |
| `GetResourceMetadata` |  |  |
| `GetResourceState` |  |  |
| `GetRoomKeyForGameViewport` | `() -> whole` |  |
| `GetSafeCoordForPed` | `(x, y, z, yes/no = 0, whole = 0) -> yes/no, vector3` |  |
| `GetSafeZoneSize` |  |  |
| `GetScenarioPointCoords` | `(scenario point, yes/no = 1) -> vector3` |  |
| `GetScenarioPointHeading` | `(scenario point, yes/no = 1) -> heading` |  |
| `GetScenarioPointPedIsUsing` | `(entity, yes/no = 0) -> entity` |  |
| `GetScenarioPointType` | `(scenario point) -> hash` |  |
| `GetScenarioPointTypePedIsUsing` | `(entity) -> whole` |  |
| `GetScreenCoordFromWorldCoord` | `(x, y, z) -> yes/no, number, number` |  |
| `GetScreenEffectIsActive` |  |  |
| `GetScreenResolution` |  |  |
| `GetScriptTaskActionTime` | `(entity, hash = 0) -> number` |  |
| `GetScriptTaskStatus` | `(entity, hash = 0, anything = 0) -> whole` |  |
| `GetScriptTimeWithinFrameInMicroseconds` | `() -> number` |  |
| `GetScriptedCoverPointCoords` | `(whole or name = 0) -> vector3` |  |
| `GetSeatPedIsTryingToEnter` | `(entity) -> whole` |  |
| `GetSeatPedIsUsing` | `(entity) -> whole` |  |
| `GetSelectedPedWeapon` | `(entity) -> hash` |  |
| `GetSequenceProgress` | `(entity) -> whole` |  |
| `GetShapeTestResult` | `(whole) -> whole, whole, vector3, vector3, entity` |  |
| `GetShapeTestResultEx` |  |  |
| `GetSnowLevel` | `() -> number` |  |
| `GetStaminaDepletionMultiplier` | `(entity) -> number` |  |
| `GetStaminaRechargeMultiplier` | `(entity) -> number` |  |
| `GetStateBagKeys` |  |  |
| `GetStateBagNameForEntity` |  |  |
| `GetStateBagValue` |  |  |
| `GetStatusOfSaveHighQualityPhoto` | `() -> whole` |  |
| `GetStatusOfSavegameOperation` | `(whole or name = 0) -> whole` |  |
| `GetStatusOfSortedListOperation` | `() -> whole` |  |
| `GetStatusOfTakeHighQualityPhoto` | `() -> whole` |  |
| `GetStreetNameAtCoord` | `(x, y, z) -> hash, hash` |  |
| `GetStreetNameFromHashKey` |  |  |
| `GetSystemTime` | `() -> whole` |  |
| `GetSystemTimeStep` | `() -> number` |  |
| `GetTaskCombatReadyToShoot` | `(entity) -> yes/no` |  |
| `GetTextScaleHeight` |  |  |
| `GetTimeDifference` | `(whole or name = 0, whole or name = 0) -> whole` |  |
| `GetTimeSinceLastDeath` | `() -> whole` |  |
| `GetTimeSinceLastNearMiss` | `(player) -> whole` |  |
| `GetTimeSinceLastSeenByLaw` | `(player, whole or name = 0, yes/no = 0) -> number` |  |
| `GetTimeSincePlayerDroveAgainstTraffic` | `(player) -> whole` |  |
| `GetTimeSincePlayerDroveOnPavement` | `(player) -> whole` |  |
| `GetTimeSincePlayerHitPed` | `(player) -> whole` |  |
| `GetTimeSincePlayerHitVehicle` | `(player) -> whole` |  |
| `GetTimecycleModifierIndex` | `() -> whole` |  |
| `GetTotalPedDamageFromAi` | `(entity) -> number` |  |
| `GetTrainCar` | `(entity) -> entity` |  |
| `GetTrainCarriage` | `(entity, whole or name = 0) -> entity` |  |
| `GetTrainCarriageTrailerNumber` | `(entity) -> whole` |  |
| `GetTransportConfigFlag` | `(entity, whole or name = 0) -> yes/no` |  |
| `GetTvVolume` | `() -> number` |  |
| `GetUsingnightvision` | `() -> yes/no` |  |
| `GetUsingseethrough` | `() -> yes/no` |  |
| `GetUtcTime` |  |  |
| `GetVehicleAcceleration` | `(entity, whole or name = 0) -> number` |  |
| `GetVehicleAttachedToCargobob` | `(entity) -> entity` |  |
| `GetVehicleBodyHealth` | `(entity) -> number` |  |
| `GetVehicleCauseOfDestruction` | `(entity) -> hash` |  |
| `GetVehicleClass` | `(entity) -> hash` |  |
| `GetVehicleColor` |  |  |
| `GetVehicleColours` |  |  |
| `GetVehicleCustomPrimaryColour` |  |  |
| `GetVehicleCustomSecondaryColour` |  |  |
| `GetVehicleDirtLevel` | `(entity) -> number` |  |
| `GetVehicleDoorAngleRatio` | `(entity, whole or name = 0) -> number` |  |
| `GetVehicleDoorLockStatus` | `(entity) -> whole` |  |
| `GetVehicleDoorsLockedForPlayer` | `(entity, entity) -> yes/no` |  |
| `GetVehicleEngineHealth` | `(entity) -> number` |  |
| `GetVehicleEnveffScale` | `(entity) -> number` |  |
| `GetVehicleEstimatedMaxSpeed` | `(entity) -> number` |  |
| `GetVehicleFromIndexedItem` | `(whole or name = 0) -> entity` |  |
| `GetVehicleFuelLevel` |  |  |
| `GetVehicleIndividualDoorLockStatus` | `(entity, whole or name = 0) -> whole` |  |
| `GetVehicleKit` | `(entity) -> hash` |  |
| `GetVehicleLayoutHash` | `(entity) -> hash` |  |
| `GetVehicleLivery` |  |  |
| `GetVehicleLiveryCount` |  |  |
| `GetVehicleMaxNumberOfPassengers` | `(entity) -> whole` |  |
| `GetVehicleMod` |  |  |
| `GetVehicleModelNumberOfSeats` | `(model) -> whole` |  |
| `GetVehicleModelValue` | `(whole or name = 0) -> hash` |  |
| `GetVehicleNameHash` | `(entity) -> hash` |  |
| `GetVehicleNeonLightsColor` |  |  |
| `GetVehicleNeonLightsColour` |  |  |
| `GetVehicleNodeIsGpsAllowed` | `(whole or name = 0) -> yes/no` |  |
| `GetVehicleNodePosition` |  |  |
| `GetVehicleNumOfBrokenLoosenParts` | `(entity) -> number` |  |
| `GetVehicleNumOfBrokenOffParts` | `(entity) -> whole` |  |
| `GetVehicleNumberOfPassengers` | `(entity) -> whole` |  |
| `GetVehicleNumberOfWheels` |  |  |
| `GetVehicleNumberPlateText` |  |  |
| `GetVehiclePart` | `(entity, hash) -> hash` |  |
| `GetVehiclePartColor` | `(hash) -> yes/no, whole, whole, whole` |  |
| `GetVehiclePartSlot` | `(hash) -> hash` |  |
| `GetVehiclePedIsEntering` | `(entity, yes/no = 0) -> entity` |  |
| `GetVehiclePedIsIn` | `(entity, yes/no = 0) -> entity` |  |
| `GetVehiclePedIsTryingToEnter` | `(entity, yes/no = 0) -> entity` |  |
| `GetVehiclePedIsUsing` | `(entity, yes/no = 0) -> entity` |  |
| `GetVehiclePetrolTankHealth` | `(entity) -> number` |  |
| `GetVehiclePlateType` | `(entity) -> hash` |  |
| `GetVehiclePropSet` | `(entity, whole or name = 0) -> entity` |  |
| `GetVehicleRadioStation` | `(entity) -> hash` |  |
| `GetVehicleSlotParts` |  |  |
| `GetVehicleSlots` |  |  |
| `GetVehicleType` |  |  |
| `GetVehicleTyresCanBurst` | `(entity) -> yes/no` |  |
| `GetVehicleWaypointProgress` | `(entity) -> whole` |  |
| `GetVehicleWaypointTargetPoint` | `(entity) -> whole` |  |
| `GetVehicleWheelCount` | `(entity) -> whole` |  |
| `GetVehicleWheelsCanBreak` | `(entity) -> yes/no` |  |
| `GetVehicleWindowTint` |  |  |
| `GetVimpMovementInput` |  |  |
| `GetVimpVoiceState` |  |  |
| `GetVolumeCoords` | `(whole or name = 0) -> vector3` |  |
| `GetVolumeLockRequestStatus` | `(whole or name = 0) -> whole` |  |
| `GetVolumeRotation` | `(whole or name = 0) -> vector3 in degrees` |  |
| `GetVolumeScale` | `(whole or name = 0) -> vector3` |  |
| `GetWantedLevelRadius` | `(whole or name = 0) -> number` |  |
| `GetWantedLevelThreshold` | `(whole or name = 0) -> whole` |  |
| `GetWantedScore` | `(player) -> whole` |  |
| `GetWaterHeight` | `(x, y, z) -> yes/no, number` |  |
| `GetWaterHeightNoWaves` | `(x, y, z) -> yes/no, number` |  |
| `GetWaypointCoords` | `() -> vector3` |  |
| `GetWaypointDistanceAlongRoute` | `(whole or name = 0, whole or name = 0) -> number` |  |
| `GetWeaponDamageType` |  |  |
| `GetWeaponObjectFromPed` | `(entity) -> entity` |  |
| `GetWeaponObjectTintIndex` | `(entity) -> whole` |  |
| `GetWeapontypeGroup` | `(hash) -> hash` |  |
| `GetWindSpeed` | `() -> number` |  |
| `GetWorldPositionOfEntityBone` | `(entity, whole) -> vector3` |  |
| `GivePedHashCommand` | `(entity, yes/no = 0, whole or name = 0)` |  |
| `GivePedPickupObject` | `(entity, entity, yes/no = 0)` |  |
| `GiveWeaponCollectionToPed` | `(entity, hash = 0, hash = 0)` |  |
| `GiveWeaponToPed` |  |  |
| `GlobalState` |  |  |
| `GloballyBlockInteractionByName` | `(hash = 0)` |  |
| `GrantInteraction` | `(whole or name = 0)` |  |
| `GrantInteractionGroup` | `(whole or name = 0)` |  |
| `HasAnimDictLoaded` | `(hash) -> yes/no` |  |
| `HasAnimEventFired` | `(entity, hash = 0) -> yes/no` |  |
| `HasAnimSetLoaded` | `(whole or name = 0) -> yes/no` |  |
| `HasBulletImpactedEntity` | `(entity, whole or name = 0, yes/no = 0) -> yes/no` |  |
| `HasBulletImpactedInArea` | `(x, y, z = 0, number = 0, yes/no = 0, yes/no = 0) -> yes/no` |  |
| `HasClipSetLoaded` | `(whole or name = 0) -> yes/no` |  |
| `HasCollisionForModelLoaded` | `(hash = 0, entity = 0) -> yes/no` |  |
| `HasCollisionLoadedAroundEntity` | `(entity) -> yes/no` |  |
| `HasCollisionLoadedAroundPosition` | `(x, y, z = 0) -> yes/no` |  |
| `HasEntityBeenDamagedByAnyObject` | `(entity) -> yes/no` |  |
| `HasEntityBeenDamagedByAnyPed` | `(entity) -> yes/no` |  |
| `HasEntityBeenDamagedByAnyVehicle` | `(entity) -> yes/no` |  |
| `HasEntityBeenDamagedByEntity` | `(entity, entity, yes/no = 1) -> yes/no` |  |
| `HasEntityClearLosToCoord` | `(entity, x, y, z = 0, yes/no = 0, yes/no = 0) -> yes/no` |  |
| `HasEntityClearLosToEntity` | `(entity, entity, yes/no = 0, yes/no = 0) -> yes/no` |  |
| `HasEntityCollidedWithAnything` | `(entity) -> yes/no` |  |
| `HasInstantFillVehiclePopulationFinished` | `() -> yes/no` |  |
| `HasModelLoaded` | `(model) -> yes/no` |  |
| `HasMotionTypeAssetLoaded` | `(hash = 0, entity) -> yes/no` |  |
| `HasNamedPtfxAssetLoaded` | `(hash) -> yes/no` |  |
| `HasObjectBeenBroken` | `(entity, yes/no = 0) -> yes/no` |  |
| `HasPedBeenShovedRecently` | `(entity, whole or name = 0) -> yes/no` |  |
| `HasPedEmotionalPresetLoaded` | `(entity, whole or name = 0) -> yes/no` |  |
| `HasPedGotWeapon` | `(entity, hash, yes/no = 0) -> yes/no` |  |
| `HasPedShotRecently` | `(entity, number = 0) -> yes/no` |  |
| `HasPlayerBeenFoundByLawActiveSearch` | `(player, whole or name = 0, yes/no = 0) -> yes/no` |  |
| `HasPropSetLoaded2` | `(hash = 0) -> yes/no` |  |
| `HasRequestedCarriableConfigLoaded` | `(hash = 0, entity) -> yes/no` |  |
| `HasScenarioTypeLoaded` | `(hash = 0, anything = 0) -> yes/no` |  |
| `HasScriptWithNameHashLoaded` | `(hash = 0) -> yes/no` |  |
| `HasTrainLoaded` | `(entity) -> yes/no` |  |
| `HasVehicleGotProjectileAttached` | `(entity, entity, hash = 0, whole or name = 0) -> yes/no` |  |
| `HaveAllStreamingRequestsCompleted` |  |  |
| `HideHelpTextThisFrame` |  |  |
| `HideHudAndRadarThisFrame` |  |  |
| `HideHudComponentThisFrame` |  |  |
| `HidePedWeaponForScriptedCutscene` | `(entity, whole or name = 0)` |  |
| `HidePedWeapons` | `(entity, anything = 0, yes/no = 0)` |  |
| `HidePortablePickupWhenDetached` | `(entity, yes/no = 0)` |  |
| `HoldInteractionClear` | `(whole or name = 0)` |  |
| `IncludeInteraction` | `(whole or name = 0)` |  |
| `IncludeInteractionGroup` | `(whole or name = 0)` |  |
| `InstantlyFillPedPopulation` | `()` |  |
| `InstantlyFillVehiclePopulation` | `()` |  |
| `InvalidateIdleCam` |  |  |
| `InvalidateVehicleIdleCam` |  |  |
| `InventoryGetInventoryIdFromPed` | `(entity) -> whole` |  |
| `InventoryReleaseItemCollection` | `(whole or name = 0) -> yes/no` |  |
| `InverseKinematicsIsActive` | `(entity, whole or name = 0) -> yes/no` |  |
| `InverseKinematicsSetDisabledForPed` | `(entity, whole or name = 0, yes/no = 0)` |  |
| `InvokeNative` |  |  |
| `IplGroupSwapIsActive` | `() -> yes/no` |  |
| `IsAimCamActive` | `() -> yes/no` |  |
| `IsAmbientSpeechDisabled` | `(entity) -> yes/no` |  |
| `IsAmbientSpeechPlaying` | `(entity) -> yes/no` |  |
| `IsAmmoValid` | `(whole or name = 0) -> yes/no` |  |
| `IsAnimalSkinned` | `(entity) -> yes/no` |  |
| `IsAnyConversationPlaying` | `(yes/no = 0) -> yes/no` |  |
| `IsAnyHostilePedNearPoint` | `(entity, x, y, z = 0, number = 0) -> yes/no` |  |
| `IsAnyPedNearPoint` |  |  |
| `IsAnyPedRappellingFromHeli` | `(entity) -> yes/no` |  |
| `IsAnyPositionalSpeechPlaying` | `() -> yes/no` |  |
| `IsAnySpeechPlaying` | `(entity) -> yes/no` |  |
| `IsAnyVehicleNearPoint` |  |  |
| `IsAreaOccupied` | `(x, y, z = 0, x, y, z = 0, yes/no = 0, yes/no = 0, yes/no = 0, yes/no = 0, yes/no = 0, entity = 0, yes/no = 0) -> yes/no` |  |
| `IsAudioSceneActive` | `(whole or name = 0) -> yes/no` |  |
| `IsBigVehicle` | `(entity) -> yes/no` |  |
| `IsBlipAttachedToAnyEntity` | `(whole or name = 0) -> yes/no` |  |
| `IsBoatAnchored` | `(entity) -> yes/no` |  |
| `IsBoatGrounded` | `(entity, number = 0, number = 0) -> yes/no` |  |
| `IsBulletInArea` | `(x, y, z = 0, number = 0, yes/no = 0) -> yes/no` |  |
| `IsCamActive` | `(whole) -> yes/no` |  |
| `IsCamDataDictLoaded` | `(whole or name = 0) -> yes/no` |  |
| `IsCamInterpolating` | `(whole) -> yes/no` |  |
| `IsCamRendering` | `(whole or name = 0) -> yes/no` |  |
| `IsCamShaking` | `(whole or name = 0) -> yes/no` |  |
| `IsCinematicCamRendering` | `() -> yes/no` |  |
| `IsCinematicCamShaking` | `() -> yes/no` |  |
| `IsCinematicFirstPersonVehicleInteriorCamRendering` | `() -> yes/no` |  |
| `IsCinematicIdleCamRendering` | `() -> yes/no` |  |
| `IsCollisionMarkedOutside` | `(x, y, z = 0) -> yes/no` |  |
| `IsColshapeCircle` |  |  |
| `IsColshapeCuboid` |  |  |
| `IsColshapeCylinder` |  |  |
| `IsColshapeEntityTypeSet` |  |  |
| `IsColshapePolygon` |  |  |
| `IsColshapeRectangle` |  |  |
| `IsColshapeSphere` |  |  |
| `IsCommerceDataFetchInProgress` | `() -> yes/no` |  |
| `IsCommerceDataValid` | `() -> yes/no` |  |
| `IsControlEnabled` |  |  |
| `IsControlJustPressed` | `(whole, hash) -> yes/no` |  |
| `IsControlJustReleased` | `(whole, hash) -> yes/no` |  |
| `IsControlPressed` | `(whole, hash) -> yes/no` |  |
| `IsControlReleased` | `(whole, hash) -> yes/no` |  |
| `IsConversationPedDead` | `(entity) -> yes/no` |  |
| `IsDisabledControlJustPressed` |  |  |
| `IsDisabledControlJustReleased` |  |  |
| `IsDisabledControlPressed` |  |  |
| `IsDisabledControlReleased` |  |  |
| `IsDisabledRawKeyDown` |  |  |
| `IsDisabledRawKeyPressed` |  |  |
| `IsDisabledRawKeyReleased` |  |  |
| `IsDisabledRawKeyUp` |  |  |
| `IsDoorRegisteredWithSystem` |  |  |
| `IsDuiAvailable` |  |  |
| `IsDuplicityVersion` |  |  |
| `IsEntityAMissionEntity` | `(entity) -> yes/no` |  |
| `IsEntityAPed` | `(entity) -> yes/no` |  |
| `IsEntityAVehicle` | `(entity) -> yes/no` |  |
| `IsEntityAnObject` | `(entity) -> yes/no` |  |
| `IsEntityAtCoord` | `(entity, x, y, z = 0, x, y, z = 0, yes/no = 0, yes/no = 0, whole or name = 0) -> yes/no` |  |
| `IsEntityAtEntity` | `(entity, entity, x, y, z = 0, yes/no = 0, yes/no = 0, whole or name = 0) -> yes/no` |  |
| `IsEntityAttached` | `(entity) -> yes/no` |  |
| `IsEntityAttachedToAnyObject` | `(entity) -> yes/no` |  |
| `IsEntityAttachedToAnyPed` | `(entity) -> yes/no` |  |
| `IsEntityAttachedToAnyVehicle` | `(entity) -> yes/no` |  |
| `IsEntityAttachedToEntity` | `(entity, entity) -> yes/no` |  |
| `IsEntityAttachedToHandlerFrame` | `(entity, entity) -> yes/no` |  |
| `IsEntityBeingDamagedByFire` | `(entity) -> yes/no` |  |
| `IsEntityConsumedByFire` | `(entity) -> yes/no` |  |
| `IsEntityDead` | `(entity) -> yes/no` |  |
| `IsEntityFrozen` | `(entity) -> yes/no` |  |
| `IsEntityFullyLooted` | `(entity) -> yes/no` |  |
| `IsEntityInAir` | `(entity) -> yes/no` |  |
| `IsEntityInAngledArea` |  |  |
| `IsEntityInArea` | `(entity, x, y, z = 0, x, y, z = 0, yes/no = 0, yes/no = 0, whole or name = 0) -> yes/no` |  |
| `IsEntityInWater` | `(entity) -> yes/no` |  |
| `IsEntityOccluded` | `(entity) -> yes/no` |  |
| `IsEntityOnFire` | `(entity) -> yes/no` |  |
| `IsEntityOnScreen` | `(entity) -> yes/no` |  |
| `IsEntityOnTrainTrack` | `(entity) -> yes/no` |  |
| `IsEntityPlayingAnim` | `(entity, hash, hash, whole = 3) -> yes/no` |  |
| `IsEntityPlayingAnimScene` | `(entity, whole or name = 0, entity) -> yes/no` |  |
| `IsEntityStatic` | `(entity) -> yes/no` |  |
| `IsEntityTouchingEntity` | `(entity, entity) -> yes/no` |  |
| `IsEntityUpright` | `(entity, heading = 0) -> yes/no` |  |
| `IsEntityUpsidedown` | `(entity) -> yes/no` |  |
| `IsEntityVisible` | `(entity) -> yes/no` |  |
| `IsEntityVisibleToScript` | `(entity) -> yes/no` |  |
| `IsEntityWaitingForWorldCollision` | `(entity) -> yes/no` |  |
| `IsEntryPointForSeatClear` | `(entity, entity, whole or name = 0, yes/no = 0, yes/no = 0) -> yes/no` |  |
| `IsExplosionActiveInArea` | `(whole or name = 0, x, y, z = 0, x, y, z = 0) -> yes/no` |  |
| `IsExplosionInArea` | `(whole or name = 0, x, y, z = 0, x, y, z = 0) -> yes/no` |  |
| `IsExplosionInSphere` | `(whole or name = 0, x, y, z = 0, number = 0) -> yes/no` |  |
| `IsExplosionInVolume` | `(whole or name = 0, whole or name = 0) -> yes/no` |  |
| `IsFirstPersonAimCamActive` | `() -> yes/no` |  |
| `IsFirstPersonCameraActive` | `(yes/no = 0, yes/no = 0, yes/no = 0) -> yes/no` |  |
| `IsFlashLightOn` | `(entity) -> yes/no` |  |
| `IsGameInControlOfMusic` | `() -> yes/no` |  |
| `IsGameplayCamLookingBehind` | `() -> yes/no` |  |
| `IsGameplayCamRendering` | `() -> yes/no` |  |
| `IsGameplayCamShaking` | `() -> yes/no` |  |
| `IsGameplayHintActive` | `() -> yes/no` |  |
| `IsGuardPedInvestigating` | `(entity, yes/no = 0) -> yes/no` |  |
| `IsHeliPartBroken` | `(entity, yes/no = 0, yes/no = 0, yes/no = 0) -> yes/no` |  |
| `IsHelpMessageBeingDisplayed` |  |  |
| `IsHudHidden` |  |  |
| `IsIncidentValid` | `(whole or name = 0, yes/no = 0) -> yes/no` |  |
| `IsInputDisabled` |  |  |
| `IsInstantlyFillPedPopulationFinished` | `() -> yes/no` |  |
| `IsInteractionGroupValid` | `(whole or name = 0) -> yes/no` |  |
| `IsInteriorEntitySetActive` | `(whole or name = 0, whole or name = 0) -> yes/no` |  |
| `IsInteriorEntitySetValid` | `(whole or name = 0, whole or name = 0) -> yes/no` |  |
| `IsInteriorPropEnabled` |  |  |
| `IsInteriorReady` | `(whole) -> yes/no` |  |
| `IsInteriorScene` | `(entity) -> yes/no` |  |
| `IsInterpolatingFromScriptCams` | `() -> yes/no` |  |
| `IsInterpolatingToScriptCams` | `() -> yes/no` |  |
| `IsIplActive` |  |  |
| `IsItemsetValid` | `(whole or name = 0) -> yes/no` |  |
| `IsJapaneseVersion` | `() -> yes/no` |  |
| `IsLawIncidentActive` | `(player, whole or name = 0, yes/no = 0) -> yes/no` |  |
| `IsLoadSceneActive` | `() -> yes/no` |  |
| `IsLoadSceneLoaded` | `() -> yes/no` |  |
| `IsLookInverted` | `() -> yes/no` |  |
| `IsMapEntityPinned` | `(whole or name = 0) -> yes/no` |  |
| `IsMetaPedUsingComponent` | `(entity, whole or name = 0) -> yes/no` |  |
| `IsMissionNewsStoryUnlocked` | `(whole or name = 0) -> yes/no` |  |
| `IsModelAPed` | `(model) -> yes/no` |  |
| `IsModelAVehicle` | `(model) -> yes/no` |  |
| `IsModelInCdimage` | `(model) -> yes/no` |  |
| `IsModelValid` | `(model) -> yes/no` |  |
| `IsMoveBlendRatioRunning` | `(number = 0) -> yes/no` |  |
| `IsMoveBlendRatioSprinting` | `(number = 0) -> yes/no` |  |
| `IsNavmeshLoadedInArea` | `(x, y, z = 0, x, y, z = 0) -> yes/no` |  |
| `IsNetworkLoadingScene` |  |  |
| `IsNuiFocusKeepingInput` |  |  |
| `IsNuiFocused` |  |  |
| `IsObjectNearPoint` |  |  |
| `IsPauseMenuActive` |  |  |
| `IsPedAPlayer` | `(entity) -> yes/no` |  |
| `IsPedActiveInScenario` | `(entity, yes/no = 0) -> yes/no` |  |
| `IsPedArmed` | `(entity, whole) -> yes/no` |  |
| `IsPedArrestingAnyPed` | `(entity) -> yes/no` |  |
| `IsPedBeingArrested` | `(entity) -> yes/no` |  |
| `IsPedBeingHogtied` | `(entity) -> yes/no` |  |
| `IsPedBeingJacked` | `(entity) -> yes/no` |  |
| `IsPedBeingStealthKilled` | `(entity) -> yes/no` |  |
| `IsPedBeingStunned` | `(entity, whole = 0) -> yes/no` |  |
| `IsPedCarryingSomething` | `(entity, hash = 0) -> yes/no` |  |
| `IsPedCarryingWeapon` | `(entity, hash = 0) -> yes/no` |  |
| `IsPedClimbing` | `(entity) -> yes/no` |  |
| `IsPedClimbingLadder` | `(entity) -> yes/no` |  |
| `IsPedComponentVariationValid` |  |  |
| `IsPedCowering` | `(entity) -> yes/no` |  |
| `IsPedCuffed` | `(entity) -> yes/no` |  |
| `IsPedCurrentWeaponHolstered` | `(entity) -> yes/no` |  |
| `IsPedDeadOrDying` | `(entity) -> yes/no` |  |
| `IsPedDefensiveAreaActive` | `(entity, yes/no = 0) -> yes/no` |  |
| `IsPedDiving` | `(entity) -> yes/no` |  |
| `IsPedDoingDriveby` | `(entity) -> yes/no` |  |
| `IsPedDrunk` | `(entity) -> yes/no` |  |
| `IsPedDucking` | `(entity) -> yes/no` |  |
| `IsPedEnteringAnyTransport` | `(entity) -> yes/no` |  |
| `IsPedEnteringTransport` | `(entity, entity, yes/no = 0) -> yes/no` |  |
| `IsPedExitingScenario` | `(entity, yes/no = 0) -> yes/no` |  |
| `IsPedExitingTransport` | `(entity, entity) -> yes/no` |  |
| `IsPedFacingPed` | `(entity, entity, heading = 0) -> yes/no` |  |
| `IsPedFalling` | `(entity) -> yes/no` |  |
| `IsPedFallingOver` | `(entity) -> yes/no` |  |
| `IsPedFatallyInjured` | `(entity) -> yes/no` |  |
| `IsPedFleeing` | `(entity) -> yes/no` |  |
| `IsPedGesturing` | `(entity) -> yes/no` |  |
| `IsPedGettingIntoAVehicle` | `(entity) -> yes/no` |  |
| `IsPedGettingUp` | `(entity) -> yes/no` |  |
| `IsPedGoingIntoCover` | `(entity) -> yes/no` |  |
| `IsPedGroupLeader` | `(entity, entity) -> yes/no` |  |
| `IsPedGroupMember` | `(entity, entity, yes/no = 0) -> yes/no` |  |
| `IsPedHeadingTowardsPosition` | `(entity, x, y, z = 0, heading = 0) -> yes/no` |  |
| `IsPedHelmetVisorUp` | `(entity) -> yes/no` |  |
| `IsPedHuman` | `(entity) -> yes/no` |  |
| `IsPedInAnyBoat` | `(entity) -> yes/no` |  |
| `IsPedInAnyConversation` | `(entity, yes/no = 0) -> yes/no` |  |
| `IsPedInAnyHeli` |  |  |
| `IsPedInAnyPlane` |  |  |
| `IsPedInAnyVehicle` | `(entity, yes/no = 0) -> yes/no` |  |
| `IsPedInCombat` | `(entity, entity) -> yes/no` |  |
| `IsPedInCurrentConversation` | `(whole or name = 0, entity, yes/no = 0) -> yes/no` |  |
| `IsPedInGroup` | `(entity, yes/no = 0) -> yes/no` |  |
| `IsPedInMeleeCombat` | `(entity) -> yes/no` |  |
| `IsPedInNavigableWater` | `(entity) -> yes/no` |  |
| `IsPedInParachuteFreeFall` | `(entity) -> yes/no` |  |
| `IsPedInPoint` | `(entity, x, y, z = 0, number = 0, yes/no = 0) -> yes/no` |  |
| `IsPedInVehicle` | `(entity, entity, yes/no = 0) -> yes/no` |  |
| `IsPedInWrithe` | `(entity) -> yes/no` |  |
| `IsPedIncapacitated` | `(entity) -> yes/no` |  |
| `IsPedInjured` |  |  |
| `IsPedIntimidated` | `(entity) -> yes/no` |  |
| `IsPedInvestigating` | `(entity) -> yes/no` |  |
| `IsPedJacking` | `(entity) -> yes/no` |  |
| `IsPedJumping` | `(entity) -> yes/no` |  |
| `IsPedJumpingOutOfVehicle` | `(entity) -> yes/no` |  |
| `IsPedLanding` | `(entity) -> yes/no` |  |
| `IsPedLeadingAnyGroup` | `(entity, yes/no = 0) -> yes/no` |  |
| `IsPedLookingAtCoord` | `(entity, x, y, z = 0, number = 0) -> yes/no` |  |
| `IsPedMale` | `(entity) -> yes/no` |  |
| `IsPedOnAnyBike` | `(entity) -> yes/no` |  |
| `IsPedOnFoot` | `(entity) -> yes/no` |  |
| `IsPedOnSpecificVehicle` | `(entity, entity) -> yes/no` |  |
| `IsPedOnTransportEntity` | `(entity, entity) -> yes/no` |  |
| `IsPedOnVehicle` | `(entity, yes/no = 0) -> yes/no` |  |
| `IsPedOpeningDoor` | `(entity) -> yes/no` |  |
| `IsPedPerformingMeleeAction` | `(entity, whole or name = 0, hash = 0) -> yes/no` |  |
| `IsPedRagdoll` | `(entity) -> yes/no` |  |
| `IsPedReadyToRender` | `(entity) -> yes/no` |  |
| `IsPedReloading` | `(entity) -> yes/no` |  |
| `IsPedRespondingToEvent` | `(entity, hash = 0) -> yes/no` |  |
| `IsPedRespondingToThreat` | `(entity) -> yes/no` |  |
| `IsPedRunning` | `(entity) -> yes/no` |  |
| `IsPedRunningMeleeTask` | `(entity) -> yes/no` |  |
| `IsPedRunningMobilePhoneTask` | `(entity, yes/no = 0) -> yes/no` |  |
| `IsPedRunningTaskItemInteraction` | `(entity, yes/no = 0) -> yes/no` |  |
| `IsPedShooting` | `(entity) -> yes/no` |  |
| `IsPedSittingInAnyVehicle` | `(entity) -> yes/no` |  |
| `IsPedSittingInVehicle` | `(entity, entity) -> yes/no` |  |
| `IsPedSprinting` | `(entity) -> yes/no` |  |
| `IsPedStill` | `(entity) -> yes/no` |  |
| `IsPedStopped` | `(entity) -> yes/no` |  |
| `IsPedStrafing` | `(entity) -> yes/no` |  |
| `IsPedSwimming` | `(entity) -> yes/no` |  |
| `IsPedSwimmingUnderWater` | `(entity) -> yes/no` |  |
| `IsPedTryingToEnterALockedVehicle` | `(entity) -> yes/no` |  |
| `IsPedUsingActionMode` | `(entity) -> yes/no` |  |
| `IsPedUsingActionMode2` | `(entity) -> yes/no` |  |
| `IsPedUsingAnyScenario` | `(entity, yes/no = 0) -> yes/no` |  |
| `IsPedUsingScenario` |  |  |
| `IsPedUsingScenarioHash` | `(entity, hash = 0) -> yes/no` |  |
| `IsPedUsingThisScenario` | `(entity, scenario point) -> yes/no` |  |
| `IsPedVaulting` | `(entity) -> yes/no` |  |
| `IsPedVisibilityTracked` | `(entity) -> yes/no` |  |
| `IsPedWalking` | `(entity) -> yes/no` |  |
| `IsPedWeaponReadyToShoot` | `(entity) -> yes/no` |  |
| `IsPersistentCharacterDead` | `(entity) -> yes/no` |  |
| `IsPersistentCharacterValid` | `(entity) -> yes/no` |  |
| `IsPickupWeaponObjectValid` | `(entity) -> yes/no` |  |
| `IsPlayerBeingArrested` | `(player, yes/no = 0) -> yes/no` |  |
| `IsPlayerBeingArrestedC7f3` | `() -> yes/no` |  |
| `IsPlayerCommerceInfoLoaded` |  |  |
| `IsPlayerCommerceInfoLoadedExt` |  |  |
| `IsPlayerControlOn` | `(player) -> yes/no` |  |
| `IsPlayerDead` | `(player) -> yes/no` |  |
| `IsPlayerFreeAiming` | `(player) -> yes/no` |  |
| `IsPlayerFreeAimingAtEntity` | `(player, entity) -> yes/no` |  |
| `IsPlayerFreeFocusing` | `(player) -> yes/no` |  |
| `IsPlayerFreeForAmbientTask` | `(player) -> yes/no` |  |
| `IsPlayerOnline` | `() -> yes/no` |  |
| `IsPlayerPlaying` | `(player) -> yes/no` |  |
| `IsPlayerSwitchInProgress` | `() -> yes/no` |  |
| `IsPlayerTargettingAnything` | `(player) -> yes/no` |  |
| `IsPlayerTargettingEntity` | `(player, entity, yes/no = 0) -> yes/no` |  |
| `IsPlayerTeleportActive` | `() -> yes/no` |  |
| `IsPlayerWantedLevelGreater` | `(player, whole or name = 0) -> yes/no` |  |
| `IsPointInAngledArea` | `(entity, x, y, z = 0, x, y, z = 0, number = 0, yes/no = 0, yes/no = 0) -> yes/no` |  |
| `IsPointInVolume` | `(whole or name = 0, x, y, z = 0) -> yes/no` |  |
| `IsPointInsideColshape` |  |  |
| `IsPointOnRoad` | `(x, y, z, anything) -> yes/no` |  |
| `IsPositionOccupied` | `(x, y, z = 0, number = 0, yes/no = 0, yes/no = 0, yes/no = 0, yes/no = 0, yes/no = 0, entity = 0, yes/no = 0) -> yes/no` |  |
| `IsProjectileInArea` | `(x, y, z = 0, x, y, z = 0, yes/no = 0) -> yes/no` |  |
| `IsProjectileTypeInArea` | `(x, y, z = 0, x, y, z = 0, hash = 0, yes/no = 0) -> yes/no` |  |
| `IsProjectileTypeWithinDistance` | `(x, y, z = 0, hash = 0, number = 0, yes/no = 0) -> yes/no` |  |
| `IsRadarHidden` |  |  |
| `IsRadioRetuning` | `() -> yes/no` |  |
| `IsRawKeyDown` |  |  |
| `IsRawKeyPressed` |  |  |
| `IsRawKeyReleased` |  |  |
| `IsRawKeyUp` |  |  |
| `IsRecipeAvailableForVehicle` | `(entity, whole or name = 0) -> yes/no` |  |
| `IsScarlett` |  |  |
| `IsScenarioBlockingAreaValid` | `(whole or name = 0) -> yes/no` |  |
| `IsScreenFadedIn` | `() -> yes/no` |  |
| `IsScreenFadedOut` | `() -> yes/no` |  |
| `IsScreenFadingIn` | `() -> yes/no` |  |
| `IsScreenFadingOut` | `() -> yes/no` |  |
| `IsScriptGlobalShaking` | `() -> yes/no` |  |
| `IsScriptedConversationCreated` | `(whole or name = 0) -> yes/no` |  |
| `IsScriptedConversationLoaded` | `(whole or name = 0) -> yes/no` |  |
| `IsScriptedConversationPlaying` | `(whole or name = 0) -> yes/no` |  |
| `IsScriptedConversionOngoing` | `(whole or name = 0) -> yes/no` |  |
| `IsScriptedSpeechPlaying` | `(entity) -> yes/no` |  |
| `IsShockingEventInSphere` | `(whole or name = 0, x, y, z = 0, number = 0) -> yes/no` |  |
| `IsSpecialAbilityActive` | `(player, whole or name = 0) -> yes/no` |  |
| `IsSpecialAbilityEnabled` | `(player, whole or name = 0) -> yes/no` |  |
| `IsSphereVisible` | `(x, y, z = 0, number = 0) -> yes/no` |  |
| `IsStuntJumpInProgress` | `() -> yes/no` |  |
| `IsSwitchReadyForDescent` | `() -> yes/no` |  |
| `IsSwitchSkippingDescent` | `() -> yes/no` |  |
| `IsSwitchToMultiFirstpartFinished` | `() -> yes/no` |  |
| `IsSystemPaused` | `() -> yes/no` |  |
| `IsThisModelABike` | `(model) -> yes/no` |  |
| `IsThisModelABoat` | `(model) -> yes/no` |  |
| `IsThisModelACar` | `(model) -> yes/no` |  |
| `IsThisModelAHeli` | `(model) -> yes/no` |  |
| `IsThisModelAJetski` | `(model) -> yes/no` |  |
| `IsThisModelAPlane` | `(model) -> yes/no` |  |
| `IsThisModelATrailer` | `(model) -> yes/no` |  |
| `IsThisModelATrain` | `(model) -> yes/no` |  |
| `IsThreadActive` | `(whole or name = 0, yes/no = 0) -> yes/no` |  |
| `IsThreadExitRequested` | `() -> yes/no` |  |
| `IsTrackedEntityVisible` | `(entity) -> yes/no` |  |
| `IsTrackedPedVisibilityPercentageNotLessThan` | `(entity, number = 0) -> yes/no` |  |
| `IsTrackedPointValid` | `(whole or name = 0) -> yes/no` |  |
| `IsTrackedPointVisible` | `(whole or name = 0) -> yes/no` |  |
| `IsTransportSeatOccupied` | `(entity, whole or name = 0) -> yes/no` |  |
| `IsTurretSeat` | `(entity, whole or name = 0) -> yes/no` |  |
| `IsUsingKeyboard` |  |  |
| `IsUsingKeyboardAndMouse` |  |  |
| `IsUsingSlipstream` | `(entity) -> yes/no` |  |
| `IsValidInterior` | `(whole or name = 0) -> yes/no` |  |
| `IsVehicleAConvertible` | `(entity, yes/no = 0) -> yes/no` |  |
| `IsVehicleAlarmActivated` | `(entity) -> yes/no` |  |
| `IsVehicleAttachedToTowTruck` | `(entity, entity) -> yes/no` |  |
| `IsVehicleAttachedToTrailer` | `(entity) -> yes/no` |  |
| `IsVehicleBroughtToHalt` | `(entity) -> yes/no` |  |
| `IsVehicleDamaged` |  |  |
| `IsVehicleDoorBroken` | `(entity, whole or name = 0) -> yes/no` |  |
| `IsVehicleDoorDamaged` | `(entity, whole) -> yes/no` |  |
| `IsVehicleDoorFullyOpen` | `(entity, whole or name = 0) -> yes/no` |  |
| `IsVehicleDriveable` | `(entity, yes/no = 0, yes/no = 0) -> yes/no` |  |
| `IsVehicleEmpty` |  |  |
| `IsVehicleEngineOn` |  |  |
| `IsVehicleExtraTurnedOn` | `(entity, whole or name = 0) -> yes/no` |  |
| `IsVehicleGoingBackwards` | `(entity) -> yes/no` |  |
| `IsVehicleHighDetail` | `(entity) -> yes/no` |  |
| `IsVehicleInBurnout` | `(entity) -> yes/no` |  |
| `IsVehicleModel` | `(entity, model) -> yes/no` |  |
| `IsVehicleNeonLightEnabled` |  |  |
| `IsVehicleNodeIdValid` | `(whole or name = 0) -> yes/no` |  |
| `IsVehicleOnAllWheels` | `(entity) -> yes/no` |  |
| `IsVehicleOnFire` | `(entity) -> yes/no` |  |
| `IsVehicleRadioOn` | `(entity) -> yes/no` |  |
| `IsVehicleSearchlightOn` | `(entity) -> yes/no` |  |
| `IsVehicleSeatFree` | `(entity, whole) -> yes/no` |  |
| `IsVehicleSirenAudioOn` | `(entity) -> yes/no` |  |
| `IsVehicleSirenOn` | `(entity) -> yes/no` |  |
| `IsVehicleSprayable` | `(entity) -> yes/no` |  |
| `IsVehicleStolen` | `(entity) -> yes/no` |  |
| `IsVehicleStopped` | `(entity) -> yes/no` |  |
| `IsVehicleStoppedAtTrafficLights` | `(entity) -> yes/no` |  |
| `IsVehicleStuckOnRoof` | `(entity) -> yes/no` |  |
| `IsVehicleStuckTimerUp` | `(entity, whole or name = 0, whole or name = 0) -> yes/no` |  |
| `IsVehicleTyreBurst` | `(entity, whole, yes/no = 0) -> yes/no` |  |
| `IsVehicleUndriveable` |  |  |
| `IsVehicleWeaponDisabled` | `(entity) -> yes/no` |  |
| `IsVehicleWindowIntact` | `(entity, whole) -> yes/no` |  |
| `IsVehicleWrecked` | `(entity) -> yes/no` |  |
| `IsVimp` |  |  |
| `IsVolumeLockRequestValid2` | `(whole or name = 0) -> yes/no` |  |
| `IsWaypointActive` | `() -> yes/no` |  |
| `IsWaypointPlaybackGoingOnForPed` | `(entity, whole or name = 0) -> yes/no` |  |
| `IsWaypointPlaybackGoingOnForVehicle` | `(entity, whole or name = 0) -> yes/no` |  |
| `IsWeaponAGun` | `(hash = 0) -> yes/no` |  |
| `IsWeaponBinoculars` | `(hash = 0) -> yes/no` |  |
| `IsWeaponKit` | `(hash = 0) -> yes/no` |  |
| `IsWeaponKit2` | `(hash = 0) -> yes/no` |  |
| `IsWeaponKnife` | `(hash = 0) -> yes/no` |  |
| `IsWeaponMeleeWeapon` | `(hash = 0) -> yes/no` |  |
| `IsWeaponOneHanded` | `(hash = 0) -> yes/no` |  |
| `IsWeaponPistol` | `(hash = 0) -> yes/no` |  |
| `IsWeaponRepeater` | `(hash = 0) -> yes/no` |  |
| `IsWeaponRevolver` | `(hash = 0) -> yes/no` |  |
| `IsWeaponRifle` | `(hash = 0) -> yes/no` |  |
| `IsWeaponShotgun` | `(hash = 0) -> yes/no` |  |
| `IsWeaponSilent` | `(hash = 0) -> yes/no` |  |
| `IsWeaponSniper` | `(hash = 0) -> yes/no` |  |
| `IsWeaponThrowable` | `(hash = 0) -> yes/no` |  |
| `IsWeaponTwoHanded` | `(hash = 0) -> yes/no` |  |
| `IsWeaponValid` | `(hash) -> yes/no` |  |
| `ItemdatabaseCanEquipItemOnCategory` | `(whole or name = 0, hash = 0, hash = 0, hash = 0) -> yes/no` |  |
| `ItemdatabaseDoesItemHaveTag` | `(hash = 0, hash = 0, hash = 0) -> yes/no` |  |
| `ItemdatabaseGetAcquireCostsCount` | `(whole or name = 0, hash = 0) -> hash` |  |
| `ItemdatabaseGetAwardItemCount` | `(whole or name = 0, hash = 0) -> hash` |  |
| `ItemdatabaseGetAwardUnlockFlagCount` | `(whole or name = 0, hash = 0) -> hash` |  |
| `ItemdatabaseGetBundleAcquireCostsCount` | `(whole or name = 0, hash = 0) -> hash` |  |
| `ItemdatabaseGetBundleId` | `(whole or name = 0, hash = 0) -> whole` |  |
| `ItemdatabaseGetFitsSlotCount` | `(whole or name = 0, hash = 0) -> hash` |  |
| `ItemdatabaseGetHasSlotCount` | `(whole or name = 0, hash = 0) -> hash` |  |
| `ItemdatabaseGetItemPathset` | `(whole or name = 0, hash = 0, hash = 0) -> whole` |  |
| `ItemdatabaseGetPriorityAccessAward` | `(whole or name = 0, hash = 0) -> yes/no` |  |
| `ItemdatabaseIsBundleValid` | `(hash = 0, whole or name = 0) -> yes/no` |  |
| `ItemdatabaseIsBuyableAwardValid` | `(whole or name = 0, hash = 0) -> yes/no` |  |
| `ItemdatabaseIsIntrinsicItem` | `(whole or name = 0, hash = 0) -> yes/no` |  |
| `ItemdatabaseIsKeyValid` | `(hash = 0, whole or name = 0) -> yes/no` |  |
| `ItemdatabaseLocalizationGetNumLabelTypes` | `(whole or name = 0, whole or name = 0) -> hash` |  |
| `ItemdatabaseLocalizationGetNumValues` | `(whole or name = 0, whole or name = 0, whole or name = 0) -> hash` |  |
| `ItemdatabaseLocalizationGetType` | `(whole or name = 0, whole or name = 0, whole or name = 0) -> whole` |  |
| `ItemdatabaseLocalizationGetValue` | `(whole or name = 0, whole or name = 0, hash = 0, whole or name = 0) -> whole` |  |
| `ItemdatabaseReleaseItemCollection` | `(whole or name = 0) -> yes/no` |  |
| `KnockOffPedProp` | `(entity, anything = 0, yes/no = 0, yes/no = 0, yes/no = 0)` |  |
| `KnockPedOffVehicle` | `(entity)` |  |
| `LoadCameraDataDict` | `(whole or name = 0)` |  |
| `LoadPlayerCommerceData` |  |  |
| `LoadPlayerCommerceDataExt` |  |  |
| `LoadResourceFile` |  |  |
| `LocalPlayer` |  |  |
| `LockRadioStation` | `(whole or name = 0)` |  |
| `LockRadioStationTrackList` | `(whole or name = 0, whole or name = 0)` |  |
| `Log10` | `(number = 0) -> number` |  |
| `LowerConvertibleRoof` | `(entity, yes/no = 0)` |  |
| `LowerForkliftForks` | `(entity)` |  |
| `MakeObjectNotCarriable` | `(entity)` |  |
| `MakePedDropWeapon` | `(entity, yes/no = 0, whole or name = 0, yes/no = 0, yes/no = 0) -> entity` |  |
| `MakePedReload` | `(entity) -> yes/no` |  |
| `MapEnableRegionBlip` | `(hash = 0, hash = 0)` |  |
| `MeasureVimpText` |  |  |
| `ModifyInfiniteTrailVision` | `(entity, whole or name = 0, yes/no = 0)` |  |
| `ModifyPlayerUiPrompt` | `(player, hash = 0, whole or name = 0, yes/no = 0)` |  |
| `ModifyPlayerUiPromptForPed` | `(player, entity, hash = 0, whole or name = 0, yes/no = 0)` |  |
| `ModifyVehicleTopSpeed` | `(entity, number)` |  |
| `ModifyVolumeLockLocation` | `(whole or name = 0, x, y, z = 0)` |  |
| `MumbleAddVoiceChannelListen` |  |  |
| `MumbleAddVoiceTargetChannel` |  |  |
| `MumbleAddVoiceTargetPlayer` |  |  |
| `MumbleAddVoiceTargetPlayerByServerId` |  |  |
| `MumbleClearVoiceChannel` |  |  |
| `MumbleClearVoiceTarget` |  |  |
| `MumbleClearVoiceTargetChannels` |  |  |
| `MumbleClearVoiceTargetPlayers` |  |  |
| `MumbleCreateChannel` |  |  |
| `MumbleDoesChannelExist` |  |  |
| `MumbleGetTalkerProximity` |  |  |
| `MumbleGetVoiceChannelFromPlayer` |  |  |
| `MumbleGetVoiceChannelFromServerId` |  |  |
| `MumbleIsActive` |  |  |
| `MumbleIsConnected` |  |  |
| `MumbleIsPlayerTalking` |  |  |
| `MumbleRemoveVoiceChannelListen` |  |  |
| `MumbleRemoveVoiceTargetChannel` |  |  |
| `MumbleRemoveVoiceTargetPlayer` |  |  |
| `MumbleRemoveVoiceTargetPlayerByServerId` |  |  |
| `MumbleSetActive` |  |  |
| `MumbleSetAudioInputDistance` |  |  |
| `MumbleSetAudioInputIntent` |  |  |
| `MumbleSetAudioOutputDistance` |  |  |
| `MumbleSetServerAddress` |  |  |
| `MumbleSetSubmixForServerId` |  |  |
| `MumbleSetTalkerProximity` |  |  |
| `MumbleSetVoiceChannel` |  |  |
| `MumbleSetVoiceTarget` |  |  |
| `MumbleSetVolumeOverride` |  |  |
| `MumbleSetVolumeOverrideByServerId` |  |  |
| `NavmeshClearRequestedPath` | `(whole or name = 0) -> yes/no` |  |
| `NavmeshRequestPath` | `(entity, x, y, z = 0, x, y, z = 0, whole or name = 0) -> whole` |  |
| `NavmeshRequestedPathNumWaypoints` | `(whole or name = 0) -> whole` |  |
| `NavmeshRequestedPathQueryStatus` | `(whole or name = 0) -> hash` |  |
| `NavmeshRequestedPathWaypointByIndex` | `(whole or name = 0, whole or name = 0) -> vector3` |  |
| `NavmeshRequestedPathWaypointsFound` | `(whole or name = 0) -> yes/no` |  |
| `NavmeshRequestedPathWaypointsTerrain` | `(whole or name = 0) -> whole` |  |
| `NetToEnt` |  |  |
| `NetToObj` |  |  |
| `NetToPed` |  |  |
| `NetToVeh` |  |  |
| `NetworkCanBail` | `() -> whole` |  |
| `NetworkClearClockTimeOverride` |  |  |
| `NetworkClearVoiceChannel` |  |  |
| `NetworkDoesEntityExistWithNetworkId` |  |  |
| `NetworkDoesNetworkIdExist` |  |  |
| `NetworkGetEntityFromNetworkId` |  |  |
| `NetworkGetEntityIsNetworked` |  |  |
| `NetworkGetEntityOwner` |  |  |
| `NetworkGetFirstEntityOwner` |  |  |
| `NetworkGetNetworkIdFromEntity` |  |  |
| `NetworkGetNumConnectedPlayers` |  |  |
| `NetworkGetPlayerCoords` |  |  |
| `NetworkGetPlayerIndexFromPed` | `(entity) -> yes/no` |  |
| `NetworkGetTalkerProximity` |  |  |
| `NetworkGetThisScriptIsNetworkScript` | `() -> whole` |  |
| `NetworkHasAgeRestrictions` | `() -> yes/no` |  |
| `NetworkHasControlOfEntity` |  |  |
| `NetworkHasControlOfNetworkId` |  |  |
| `NetworkHaveOnlinePrivileges` | `() -> yes/no` |  |
| `NetworkIsInSpectatorMode` |  |  |
| `NetworkIsInTutorialSession` | `() -> whole` |  |
| `NetworkIsPlayerAParticipant` | `(whole or name = 0) -> yes/no` |  |
| `NetworkIsPlayerActive` | `(whole or name = 0) -> yes/no` |  |
| `NetworkIsPlayerConnected` |  |  |
| `NetworkIsPlayerIndexValid` | `(whole or name = 0) -> yes/no` |  |
| `NetworkIsPlayerTalking` |  |  |
| `NetworkIsSessionActive` |  |  |
| `NetworkIsSessionStarted` |  |  |
| `NetworkIsSignedOnline` | `() -> whole` |  |
| `NetworkIsVoiceActive` |  |  |
| `NetworkOverrideClockTime` |  | `turns(test, 10000, function() NetworkOverrideClockTime(0, 0, 0) end, function() NetworkOverrideClockTime(12, 0, 0) end)` |
| `NetworkRequestControlOfEntity` |  |  |
| `NetworkRequestControlOfNetworkId` |  |  |
| `NetworkResurrectLocalPlayer` | `(x, y, z = 0, heading = 0, whole or name = 0, anything = 0, entity = 0, yes/no = 0)` |  |
| `NetworkSetTalkerProximity` |  |  |
| `NetworkSetVoiceActive` |  |  |
| `NetworkSetVoiceChannel` |  |  |
| `NetworkSpawnConfigSetFlags` | `(whole or name = 0)` |  |
| `NetworkSpawnConfigSetGroundToRootOffset` | `(number = 0)` |  |
| `NetworkSpawnConfigSetLevelWaterDepth` | `(whole or name = 0)` |  |
| `NetworkSpawnConfigSetTuningFloat` | `(hash = 0, number = 0)` |  |
| `NetworkTryAccessTunableBoolHash` | `(hash = 0, hash = 0, yes/no = 0) -> yes/no` |  |
| `NetworkTryAccessTunableIntHash` | `(hash = 0, hash = 0, whole or name = 0) -> whole` |  |
| `NewLoadSceneStart` | `(x, y, z = 0, x, y, z = 0, number = 0, whole or name = 0) -> yes/no` |  |
| `NewLoadSceneStartSphere` | `(x, y, z = 0, number = 0, whole or name = 0) -> yes/no` |  |
| `NewLoadSceneStop` | `()` |  |
| `NumCrimesSuppressed` | `(player, hash = 0) -> whole` |  |
| `NumPixelsVisibleAtTrackedPoint` | `(whole or name = 0) -> whole` |  |
| `ObjToNet` |  |  |
| `OnlyCleanUpObjectWhenOutOfRange` | `(entity)` |  |
| `OverrideLodscaleThisFrame` | `(number = 0)` |  |
| `OverrideVehicleMaxSpeed` | `(entity, number = 0)` |  |
| `ParseddataGetNumChildren` | `(whole or name = 0, whole or name = 0) -> whole` |  |
| `ParseddataIsFileLoaded` | `(whole or name = 0) -> yes/no` |  |
| `ParseddataLoadFileHash` | `(hash = 0) -> whole` |  |
| `ParseddataUnloadFile` | `(whole or name = 0)` |  |
| `PauseClock` | `(yes/no = 0, anything = 0)` |  |
| `PauseScriptedConversation` | `(whole or name = 0, yes/no = 0, yes/no = 0, yes/no = 0, yes/no = 0)` |  |
| `PedApplySpeechRelationship` | `(entity, hash = 0) -> yes/no` |  |
| `PedClearLocoMotion` | `(entity)` |  |
| `PedEmotionalPresetLocoMotion` | `(entity, whole or name = 0, entity, whole or name = 0, whole or name = 0)` |  |
| `PedHasUseScenarioTask` | `(entity) -> yes/no` |  |
| `PedIsInScenarioBase` | `(entity) -> yes/no` |  |
| `PedRemoveSpeechRelationship` | `(entity, hash = 0)` |  |
| `PedSetSimplePlayerMemory` | `(entity, whole or name = 0)` |  |
| `PedToNet` |  |  |
| `PedWasKilledByHeadshot` | `(entity) -> yes/no` |  |
| `PinInteriorInMemory` | `(whole or name = 0)` |  |
| `PinMapEntity` | `(entity) -> whole` |  |
| `PlaceEntityOnGroundProperly` | `(entity, yes/no = 0) -> yes/no` |  |
| `PlaceObjectOnGroundProperly` | `(entity, yes/no = 0, yes/no = 0) -> yes/no` |  |
| `PlayFacialAnim` | `(entity, whole or name = 0, whole or name = 0)` |  |
| `PlayPain` | `(entity, whole or name = 0, number = 0, yes/no = 0, anything = 0)` |  |
| `PlaySound` | `(entity, x, y, z = 0, anything = 0, yes/no = 0)` |  |
| `PlaySoundFromScriptedPedAmbientSpeech` | `(whole or name = 0) -> whole` |  |
| `Player` |  |  |
| `PlayerId` |  |  |
| `PlayerPedId` | `() -> entity` |  |
| `PointCamAtCoord` | `(whole, x, y, z)` |  |
| `PointCamAtEntity` | `(whole, entity, x, y, z, yes/no = 1)` | `PointCamAtEntity(cam, me(), 0.0, 0.0, 0.0, true)` |
| `PointCamAtPedBone` | `(whole or name = 0, entity, whole or name = 0, x, y, z = 0, yes/no = 0)` |  |
| `PopulateNow` | `()` |  |
| `PrepareMusicEvent` | `(whole or name = 0) -> yes/no` |  |
| `PreventCollectionOfPortablePickup` | `(entity, yes/no = 0, yes/no = 0)` |  |
| `Printbool` | `(yes/no = 0)` |  |
| `Printfloat` | `(number = 0)` |  |
| `Printint` | `(whole or name = 0)` |  |
| `Printvector` | `(x, y, z = 0)` |  |
| `ProcessEntityAttachments` | `(entity)` |  |
| `ProfilerEnterScope` |  |  |
| `ProfilerExitScope` |  |  |
| `ProfilerIsRecording` |  |  |
| `PulseBlip` |  |  |
| `RaiseConvertibleRoof` | `(entity, yes/no = 0)` |  |
| `RconLog` |  |  |
| `RconPrint` |  |  |
| `ReactivatePedHeadshotExecuteSlowcam` | `(entity, yes/no = 0, yes/no = 0)` |  |
| `RefillAmmoInCurrentPedWeapon` | `(entity) -> yes/no` |  |
| `RefreshCarriedPedForPed` | `(entity, whole or name = 0, whole or name = 0, yes/no = 0)` |  |
| `RegisterClientCallback` |  |  |
| `RegisterCommand` |  |  |
| `RegisterHatedTargetsAroundPed` | `(entity, number = 0, yes/no = 0)` |  |
| `RegisterHatedTargetsInArea` | `(entity, x, y, z = 0, number = 0, yes/no = 0)` |  |
| `RegisterInteractionGroup` | `(hash = 0, x, y, z = 0, entity, x, y, z = 0, yes/no = 0, yes/no = 0, whole or name = 0, yes/no = 0, yes/no = 0) -> whole` |  |
| `RegisterKeyMapping` |  |  |
| `RegisterNUICallback` |  |  |
| `RegisterNUICallbackType` |  |  |
| `RegisterNetEvent` |  |  |
| `RegisterNuiCallback` |  |  |
| `RegisterNuiCallbackType` |  |  |
| `RegisterRawKeymap` |  |  |
| `RegisterRawNuiCallback` |  |  |
| `RegisterResourceAsEventHandler` |  |  |
| `RegisterServerEvent` |  |  |
| `RegisterTarget` | `(entity, entity, yes/no = 0)` |  |
| `ReleaseEntityVisibilityTracking` | `(entity)` |  |
| `ReleaseLockVolume` | `(whole or name = 0, whole or name = 0)` |  |
| `ReleasePedVisibilityTracking` | `(entity)` |  |
| `ReleaseScriptAudioBank` | `()` |  |
| `RemapRawKeymap` |  |  |
| `RemoveAllPedAmmo` | `(entity)` |  |
| `RemoveAllPedWeapons` |  |  |
| `RemoveAllProjectilesOfType` | `(hash = 0, yes/no = 0)` |  |
| `RemoveAllShockingEvents` | `(yes/no = 0)` |  |
| `RemoveAllShockingEventsOfType` | `(hash = 0, yes/no = 0)` |  |
| `RemoveAmbientAvoidanceRestriction` | `(whole or name = 0)` |  |
| `RemoveAnimDict` | `(hash)` |  |
| `RemoveAnimSet` | `(whole or name = 0)` |  |
| `RemoveBlip` | `(whole)` |  |
| `RemoveClipSet` | `(whole or name = 0)` |  |
| `RemoveConvarChangeListener` |  |  |
| `RemoveCoverPoint` | `(whole or name = 0)` |  |
| `RemoveDecal` | `(whole or name = 0)` |  |
| `RemoveDecalsFromObject` | `(entity)` |  |
| `RemoveDecalsFromVehicle` | `(entity)` |  |
| `RemoveDecalsInRange` | `(x, y, z = 0, number = 0)` |  |
| `RemoveDispatchSpawnBlockingArea` | `(whole or name = 0)` |  |
| `RemoveDoorFromSystem` |  |  |
| `RemoveEntityFromAudioMixGroup` | `(entity, number = 0)` |  |
| `RemoveEntityFromEntityMask` | `(entity)` |  |
| `RemoveEventHandler` |  |  |
| `RemoveFromItemset` | `(whole or name = 0, whole or name = 0)` |  |
| `RemoveGroup` | `(entity)` |  |
| `RemoveIpl` |  |  |
| `RemoveModelHide` |  |  |
| `RemoveMotionTypeAsset` | `(hash = 0, entity)` |  |
| `RemoveNamedPtfxAsset` | `(hash = 0)` |  |
| `RemoveNavmeshBlockingVolume` | `(whole or name = 0)` |  |
| `RemoveNotification` |  |  |
| `RemoveParticleFx` | `(whole or name = 0, anything = 0)` |  |
| `RemoveParticleFxFromEntity` | `(entity)` |  |
| `RemoveParticleFxInRange` | `(x, y, z = 0, number = 0)` |  |
| `RemovePedBlackboardBool` | `(entity, whole or name = 0)` |  |
| `RemovePedBlackboardFloat` | `(entity, whole or name = 0)` |  |
| `RemovePedBlackboardHash` | `(entity, whole or name = 0)` |  |
| `RemovePedBlackboardInt` | `(entity, whole or name = 0)` |  |
| `RemovePedDefensiveArea` | `(entity, yes/no = 0)` |  |
| `RemovePedEmotionalPreset` | `(entity, whole or name = 0)` |  |
| `RemovePedFromGroup` | `(entity)` |  |
| `RemovePedFromMount` | `(entity, yes/no = 0, yes/no = 0)` |  |
| `RemovePedPreferredCoverSet` | `(entity)` |  |
| `RemovePedStayOutVolume` | `(entity, whole or name = 0) -> yes/no` |  |
| `RemovePickUpRopeForCargobob` | `(entity)` |  |
| `RemovePickup` | `(entity)` |  |
| `RemovePopMultiplierArea` |  |  |
| `RemovePopMultiplierSphere` |  |  |
| `RemovePortalSettingsOverride` | `(whole or name = 0)` |  |
| `RemoveRelationshipGroup` | `(hash = 0)` |  |
| `RemoveScenarioAsset` | `(hash = 0) -> yes/no` |  |
| `RemoveScenarioBlockingArea` | `(whole or name = 0, anything = 0)` |  |
| `RemoveScenarioBlockingAreas` | `()` |  |
| `RemoveScriptFire` |  | `local function out() if fire then RemoveScriptFire(fire) fire = nil end end` |
| `RemoveScriptFirePosition` | `()` |  |
| `RemoveShockingEvent` | `(whole or name = 0) -> yes/no` |  |
| `RemoveShockingEventSpawnBlockingAreas` | `()` |  |
| `RemoveStateBagChangeHandler` |  |  |
| `RemoveTarget` | `(entity, entity)` |  |
| `RemoveVehicleCombatAvoidanceArea` | `(whole or name = 0)` |  |
| `RemoveVehicleCrewEmblem` | `(entity, whole or name = 0)` |  |
| `RemoveVehicleMod` |  |  |
| `RemoveVehiclePart` | `(entity, hash)` |  |
| `RemoveVehicleStuckCheck` | `(entity)` |  |
| `RemoveVehicleUpsidedownCheck` | `(entity)` |  |
| `RemoveVehicleWindow` | `(entity, whole)` |  |
| `RemoveWaypointRecording` | `(whole or name = 0)` |  |
| `RemoveWeaponFromPed` |  |  |
| `RenderScriptCams` | `(yes/no, yes/no = 0, whole = 0, yes/no = 1, yes/no = 0)` | `RenderScriptCams(false, false, 0, true, false)` |
| `ReportPoliceSpottedPlayer` | `(player, whole or name = 0)` |  |
| `RequestAdditionalCollisionAtCoord` | `(x, y, z = 0)` |  |
| `RequestAnimDict` | `(hash)` |  |
| `RequestCarriableConfig` | `(hash = 0, entity)` |  |
| `RequestClipSet` | `(whole or name = 0)` |  |
| `RequestCollisionAtCoord` | `(x, y, z)` |  |
| `RequestCollisionForModel` | `(hash = 0)` |  |
| `RequestEntityVisibilityTracking` | `(entity)` |  |
| `RequestIpl` |  |  |
| `RequestModel` | `(model)` |  |
| `RequestMotionTypeAsset` | `(hash = 0, entity)` |  |
| `RequestNamedPtfxAsset` | `(hash)` |  |
| `RequestPedEmotionalPreset` | `(entity, whole or name = 0)` |  |
| `RequestPedVehicleVisibilityTracking` | `(entity, yes/no = 0)` |  |
| `RequestPedVisibilityTracking` | `(entity)` |  |
| `RequestPlayerCommerceSession` |  |  |
| `RequestPropSet2` | `(hash = 0) -> yes/no` |  |
| `RequestVehicleHighDetailModel` | `(entity)` |  |
| `RequestWaypointRecording` | `(whole or name = 0)` |  |
| `RequestWeaponHighDetailModel` | `(entity)` |  |
| `ReserveAmbientPeds` | `(whole or name = 0)` |  |
| `ReserveAmbientPedsTotal` | `(whole or name = 0)` |  |
| `ResetAiMeleeWeaponDamageModifier` | `()` |  |
| `ResetAiWeaponDamageModifier` | `(entity)` |  |
| `ResetAllVehicleDirt` | `(entity)` |  |
| `ResetEntityAlpha` | `(entity)` | `turns(test, 3000, function() SetEntityAlpha(it, 60, false) end, function() ResetEntityAlpha(it) end)` |
| `ResetMinimapFow` | `(hash = 0)` |  |
| `ResetParticleFxOverride` | `(whole or name = 0)` |  |
| `ResetPedLastVehicle` | `(entity)` |  |
| `ResetPedStamina` | `(entity)` |  |
| `ResetPerscharSchedule` | `(hash = 0)` |  |
| `ResetPlayerArrestState` | `(player)` |  |
| `ResetPlayerInputGait` | `(player)` |  |
| `ResetPlayerStamina` |  |  |
| `ResetVehicleStuckTimer` | `(entity, whole or name = 0)` |  |
| `ResetVehicleWheels` | `(entity, yes/no = 0)` |  |
| `ResetWantedLevelDifficulty` | `(player)` |  |
| `RestartScriptedConversation` | `(whole or name = 0)` |  |
| `RestorePedStamina` | `(entity, number = 0)` |  |
| `RestorePlayerStamina` |  |  |
| `ResurrectPed` | `(entity)` |  |
| `RetainEntityInInterior` | `(entity, whole or name = 0)` |  |
| `RetaskPersistentCharacter` | `(entity)` |  |
| `ReviveInjuredPed` | `(entity)` |  |
| `RevivePerschar` | `(entity) -> yes/no` |  |
| `RollDownWindow` | `(entity, whole or name = 0)` | `turns(test, 3000, function() RollDownWindow(it, 0) end, function() RollUpWindow(it, 0) end)` |
| `RollDownWindows` | `(entity)` |  |
| `RollUpWindow` | `(entity, whole or name = 0)` | `turns(test, 3000, function() RollDownWindow(it, 0) end, function() RollUpWindow(it, 0) end)` |
| `RotateObject` | `(entity, heading = 0, heading = 0, yes/no = 0) -> yes/no` |  |
| `ScarlettAnswerPage` |  |  |
| `ScarlettCarried` |  |  |
| `ScarlettChangeSound` |  |  |
| `ScarlettChatHints` |  |  |
| `ScarlettChatSend` |  |  |
| `ScarlettChatTake` |  |  |
| `ScarlettDialect` |  |  |
| `ScarlettDuiOffObject` |  |  |
| `ScarlettDuiOnObject` |  |  |
| `ScarlettDuiState` |  |  |
| `ScarlettEntitiesNow` |  |  |
| `ScarlettFindMapModel` |  |  |
| `ScarlettFindSeat` |  | `turns(test, 10000, function() ScarlettUseSeat(ScarlettFindSeat()) end, function() ScarlettLeaveSeat() end)` |
| `ScarlettFindShopItems` |  |  |
| `ScarlettFindSound` |  |  |
| `ScarlettFindStreetSpot` |  |  |
| `ScarlettGameList` |  |  |
| `ScarlettGameListAnswer` |  |  |
| `ScarlettGameMoney` |  |  |
| `ScarlettGameNotice` |  |  |
| `ScarlettGetCameraOwner` |  |  |
| `ScarlettGetClothes` |  |  |
| `ScarlettGetDoors` |  |  |
| `ScarlettGetHudParts` |  |  |
| `ScarlettGetShopPrice` |  |  |
| `ScarlettGetStreet` |  |  |
| `ScarlettGetStreetGrid` |  |  |
| `ScarlettHideHud` |  |  |
| `ScarlettLeaveSeat` |  | `test.later(function() ScarlettLeaveSeat(true) end)` |
| `ScarlettMade` |  |  |
| `ScarlettMake` |  |  |
| `ScarlettMapPlates` |  | `if not ScarlettMapPlates({ { at.x, at.y + 150, 'N' }, { at.x, at.y - 150, 'S' }, { at.x + 150, at.y, 'E' }, { at.x - 150, at.y, 'W' } }, { apart = 0 }) then error('this game cannot do it: the log says why', 0) end` |
| `ScarlettMapPut` |  |  |
| `ScarlettMapRemove` |  |  |
| `ScarlettMapState` |  |  |
| `ScarlettModelName` |  |  |
| `ScarlettMotion` |  |  |
| `ScarlettMotionNow` |  |  |
| `ScarlettObjectsNow` |  |  |
| `ScarlettPhoneAdd` |  |  |
| `ScarlettPhoneDot` |  |  |
| `ScarlettPhoneGlass` |  |  |
| `ScarlettPhoneHide` |  |  |
| `ScarlettPhoneIcons` |  |  |
| `ScarlettPhoneKeys` |  |  |
| `ScarlettPhoneLock` |  |  |
| `ScarlettPhoneRemove` |  |  |
| `ScarlettPhoneState` |  |  |
| `ScarlettPhoto` |  |  |
| `ScarlettPieceInFront` |  |  |
| `ScarlettPlacedEntity` |  |  |
| `ScarlettPlacedId` |  |  |
| `ScarlettPlateOf` |  |  |
| `ScarlettPlayClip` |  |  |
| `ScarlettPlayMotion` |  |  |
| `ScarlettPlaySound` |  |  |
| `ScarlettPlayers` |  |  |
| `ScarlettPrompt` |  |  |
| `ScarlettPromptPressed` |  |  |
| `ScarlettRemovePrompt` |  |  |
| `ScarlettScreenCard` |  |  |
| `ScarlettScreenEffect` |  |  |
| `ScarlettScreenFilter` |  |  |
| `ScarlettScreenOff` |  |  |
| `ScarlettScreenState` |  |  |
| `ScarlettSetClothesNumbers` |  |  |
| `ScarlettSetGameMoney` |  |  |
| `ScarlettSoundState` |  |  |
| `ScarlettStopMotion` |  |  |
| `ScarlettStopSound` |  |  |
| `ScarlettTakePhoto` |  |  |
| `ScarlettTellLoadingScreen` |  |  |
| `ScarlettUseSeat` |  | `turns(test, 10000, function() ScarlettUseSeat(ScarlettFindSeat()) end, function() ScarlettLeaveSeat() end)` |
| `ScarlettVoiceVolume` |  |  |
| `ScarlettWatchConvars` |  |  |
| `ScarlettWatchKey` |  |  |
| `ScheduleResourceTick` |  |  |
| `ScriptOverrideEntityLootTablePermanent` | `(entity, hash = 0) -> yes/no` |  |
| `ScriptThreadIteratorGetNextThreadId` | `() -> whole` |  |
| `ScriptThreadIteratorReset` | `()` |  |
| `SendDuiMessage` |  |  |
| `SendDuiMouseDown` |  |  |
| `SendDuiMouseMove` |  |  |
| `SendDuiMouseUp` |  |  |
| `SendDuiMouseWheel` |  |  |
| `SendLoadingScreenMessage` |  |  |
| `SendNUIMessage` |  |  |
| `SendNuiMessage` |  |  |
| `SetAccuracyAgainstLocalPlayerModifier` | `(entity, number = 0)` |  |
| `SetActivateObjectPhysicsAsSoonAsItIsUnfrozen` | `(entity, yes/no = 0)` |  |
| `SetAiMeleeWeaponDamageModifier` | `(number = 0)` |  |
| `SetAiPlayerDefenseModifierAgainstAi` | `(player, number = 0)` |  |
| `SetAiWeaponDamageModifier` | `(entity)` |  |
| `SetAirDragMultiplierForPlayersVehicle` | `(player, number = 0)` |  |
| `SetAircraftPilotSkillNoiseScalar` | `(entity, number = 0)` |  |
| `SetAllMapdataCulled` | `(yes/no = 0)` |  |
| `SetAllNeutralRandomPedsFleeThisFrame` | `(player)` |  |
| `SetAllRandomPedsFleeThisFrame` | `(player)` |  |
| `SetAllVehicleGeneratorsActive` | `()` |  |
| `SetAllVehicleGeneratorsActiveInArea` | `(x, y, z = 0, x, y, z = 0, yes/no = 0, anything = 0)` |  |
| `SetAllVehicleGeneratorsDisabledForVolume` | `(whole or name = 0, yes/no = 0, yes/no = 0)` |  |
| `SetAllowAnyWeaponDrop` | `(entity, yes/no = 0)` |  |
| `SetAllowLockonToPedIfFriendly` | `(entity, yes/no = 0)` |  |
| `SetAllowVehicleExplodesOnContact` | `(entity, yes/no = 0)` |  |
| `SetAmbientPedDensityMultiplierThisFrame` | `(number = 0)` |  |
| `SetAmbientVehicleRangeMultiplierThisFrame` | `(number = 0)` |  |
| `SetAmbientVoiceName` | `(entity, whole or name = 0)` |  |
| `SetAmbientZoneState` | `(whole or name = 0, yes/no = 0, yes/no = 0)` |  |
| `SetAmmoTypeForPedWeapon` | `(entity, hash = 0, hash = 0)` |  |
| `SetAnimRate` | `(whole or name = 0, whole or name = 0, number = 0, yes/no = 0)` |  |
| `SetAnimalIsWild` | `(entity, whole or name = 0)` |  |
| `SetAnimalMood` | `(entity, yes/no = 0)` |  |
| `SetAnimalTuningBoolParam` | `(entity, whole or name = 0, yes/no = 0)` |  |
| `SetAnimalTuningFloatParam` | `(entity, whole or name = 0, number = 0)` |  |
| `SetAttributeBaseRank` | `(entity, whole or name = 0, whole or name = 0)` |  |
| `SetAudioSubmixEffectParamFloat` |  |  |
| `SetAudioSubmixEffectParamInt` |  |  |
| `SetAudioSubmixEffectRadioFx` |  |  |
| `SetAudioSubmixOutputVolumes` |  |  |
| `SetBikeOnStand` | `(entity, number = 0, number = 0)` |  |
| `SetBinkMovieAudioFrontend` | `(whole or name = 0, yes/no = 0)` |  |
| `SetBlipAlpha` |  | `turns(test, 3000, function() SetBlipAlpha(blip, 50) end, function() SetBlipAlpha(blip, 255) end)` |
| `SetBlipAsShortRange` |  |  |
| `SetBlipColour` |  |  |
| `SetBlipCoords` | `(whole, x, y, z) -> yes/no` |  |
| `SetBlipDisplay` |  |  |
| `SetBlipFlashTimer` |  |  |
| `SetBlipFlashes` |  |  |
| `SetBlipNameFromTextFile` |  |  |
| `SetBlipNameToPlayerName` | `(whole or name = 0, whole or name = 0)` |  |
| `SetBlipPriority` | `(whole or name = 0, whole or name = 0)` |  |
| `SetBlipRoute` |  |  |
| `SetBlipScale` | `(whole, number) -> yes/no` | `turns(test, 3000, function() SetBlipScale(blip, 1.8) end, function() SetBlipScale(blip, 0.6) end)` |
| `SetBlipScale2d` | `(whole or name = 0, number = 0, number = 0) -> yes/no` |  |
| `SetBlipSprite` | `(whole, hash, yes/no = 0)` |  |
| `SetBlockingOfNonTemporaryEvents` | `(entity, yes/no)` |  |
| `SetBlockingOfNonTemporaryEventsForAmbientPedsThisFrame` | `(yes/no = 0)` |  |
| `SetBoatAnchor` | `(entity, yes/no = 0)` |  |
| `SetBoatDisableAvoidance` | `(entity, yes/no = 0)` |  |
| `SetBoatIgnoreLandProbes` | `(entity, yes/no = 0)` |  |
| `SetBoatLowLodAnchorDistance` | `(entity, number = 0)` |  |
| `SetBoatRemainsAnchoredWhilePlayerIsDriver` | `(entity, yes/no = 0, yes/no = 0)` |  |
| `SetBoatSinksWhenWrecked` | `(entity, yes/no = 0)` |  |
| `SetBreakoutArchetype` | `(entity, whole or name = 0) -> whole` |  |
| `SetCalmedWaveHeightScaler` | `(number = 0)` |  |
| `SetCamActive` | `(whole, yes/no)` | `SetCamActive(cam, true)` |
| `SetCamActiveWithInterp` | `(whole, whole, whole, whole = 1, whole = 1)` |  |
| `SetCamControlsMiniMapHeading` | `(whole or name = 0, yes/no = 0)` |  |
| `SetCamCoord` | `(whole, x, y, z)` | `SetCamCoord(cam, at.x + math.cos(turn) * 5.0, at.y + math.sin(turn) * 5.0, at.z + 2.0)` |
| `SetCamFarClip` | `(whole or name = 0, number = 0)` |  |
| `SetCamFocusDistance` | `(whole or name = 0, number = 0)` |  |
| `SetCamFov` | `(whole, number)` | `SetCamFov(cam, fov)` |
| `SetCamMotionBlurStrength` | `(whole or name = 0, number = 0)` |  |
| `SetCamNearClip` | `(whole or name = 0, number = 0)` |  |
| `SetCamParams` | `(whole or name = 0, x, y, z = 0, x, y, z in degrees = 0, number = 0, whole or name = 0, whole or name = 0, whole or name = 0, whole or name = 0, yes/no = 0, yes/no = 0)` |  |
| `SetCamRot` | `(whole, x, y, z in degrees, whole = 2)` |  |
| `SetCamSplineSmoothingStyle` | `(whole or name = 0, whole or name = 0)` |  |
| `SetCanAdjustGroundClearance` | `(entity, yes/no = 0)` |  |
| `SetCanAutoVaultOnEntity` | `(entity, yes/no = 0)` |  |
| `SetCanClimbOnEntity` | `(entity, yes/no = 0)` |  |
| `SetCanResprayVehicle` | `(entity, yes/no = 0)` |  |
| `SetCargoCompartmentOpen` | `(entity, yes/no = 0, yes/no = 0, whole or name = 0)` |  |
| `SetCarriablePickupLight` | `(entity, yes/no = 0)` |  |
| `SetCinematicCamShakeAmplitude` | `(number = 0)` |  |
| `SetClockDate` | `(whole or name = 0, whole or name = 0, whole or name = 0)` |  |
| `SetClockTime` | `(whole or name = 0, whole or name = 0, whole or name = 0, yes/no = 0)` |  |
| `SetColshapeEntityType` |  |  |
| `SetCombatFloat` | `(entity, whole or name = 0, number = 0)` |  |
| `SetControlNormal` |  |  |
| `SetControlShake` | `(whole or name = 0, whole or name = 0, whole or name = 0)` |  |
| `SetControlValueNextFrame` | `(whole or name = 0, hash = 0, number = 0) -> yes/no` |  |
| `SetCorpseRagdollFriction` | `(entity, number = 0)` |  |
| `SetCreateRandomCops` | `(yes/no)` |  |
| `SetCurrWeatherState` | `(hash = 0, hash = 0, number = 0, yes/no = 0)` |  |
| `SetCurrentDefenseAgainstPlayersModifier` | `(entity, number = 0)` |  |
| `SetCurrentPedVehicleWeapon` | `(entity, hash = 0) -> yes/no` |  |
| `SetCurrentPedWeapon` | `(entity, hash, yes/no = 1)` |  |
| `SetCursorLocation` |  |  |
| `SetCursorPosition` |  |  |
| `SetCustomLawDispatchResponse` | `(player, hash = 0, whole or name = 0)` |  |
| `SetCutscenesWeaponFlashlightOnThisFrame` | `(entity, yes/no = 0)` |  |
| `SetDecisionMaker` | `(entity, hash = 0)` |  |
| `SetDecisionMakerToDefault` | `(entity)` |  |
| `SetDisableAmbientMeleeMove` | `(entity, yes/no = 0)` |  |
| `SetDisableBreaking` | `(entity, yes/no = 0)` |  |
| `SetDisableExplodeFromBodyDamageOnCollision` | `(entity, yes/no = 0)` |  |
| `SetDisableFragDamage` | `(entity, yes/no = 0)` |  |
| `SetDisablePlayerWantedLevel` | `(player, yes/no = 0)` |  |
| `SetDisablePretendOccupants` | `(entity, yes/no = 0)` |  |
| `SetDisableSuperdummy` | `(entity, yes/no = 0)` |  |
| `SetDisableVehicleEngineFires` | `(entity, yes/no = 0)` |  |
| `SetDisableVehiclePetrolTankDamage` | `(entity, yes/no = 0)` |  |
| `SetDisableVehiclePetrolTankFires` | `(entity, yes/no = 0)` |  |
| `SetDiscordAppId` |  |  |
| `SetDiscordRichPresenceAction` |  |  |
| `SetDiscordRichPresenceAsset` |  |  |
| `SetDiscordRichPresenceAssetSmall` |  |  |
| `SetDiscordRichPresenceAssetSmallText` |  |  |
| `SetDiscordRichPresenceAssetText` |  |  |
| `SetDispatchCopsForPlayer` | `(player, yes/no = 0)` |  |
| `SetDontAllowPlayerToEnterVehicleIfLockedForPlayer` | `(entity, yes/no = 0)` |  |
| `SetDoorAllowedToBeBrokenOff` | `(entity, whole or name = 0, yes/no = 0)` |  |
| `SetDrawOrigin` |  |  |
| `SetDriveTaskCruiseSpeed` | `(entity, number = 0)` |  |
| `SetDriveTaskDrivingStyle` | `(entity, hash = 0)` |  |
| `SetDriveTaskMaxCruiseSpeed` | `(entity, anything = 0)` |  |
| `SetDriverAbility` | `(entity, number = 0)` |  |
| `SetDriverAggressiveness` | `(entity, number = 0)` |  |
| `SetDriverRacingModifier` | `(entity, number = 0)` |  |
| `SetDuiUrl` |  |  |
| `SetEnableBoundAnkles` | `(entity, yes/no = 0)` |  |
| `SetEnableHandcuffs` | `(entity, yes/no = 0, yes/no = 0)` |  |
| `SetEnablePedEnveffScale` | `(entity, yes/no = 0)` |  |
| `SetEnableVehicleSlipstreaming` | `(yes/no = 0)` |  |
| `SetEntityAlpha` | `(entity, whole, yes/no = 0)` | `turns(test, 3000, function() SetEntityAlpha(it, 60, false) end, function() ResetEntityAlpha(it) end)` |
| `SetEntityAngularVelocity` | `(entity, x, y, z)` |  |
| `SetEntityAsMissionEntity` | `(entity, yes/no = 1, yes/no = 1)` |  |
| `SetEntityAsNoLongerNeeded` | `(entity)` |  |
| `SetEntityCanBeDamaged` | `(entity, yes/no)` |  |
| `SetEntityCanBeDamagedByRelationshipGroup` | `(entity, yes/no = 0, hash = 0)` |  |
| `SetEntityCanBeTargetedWithoutLos` | `(entity, yes/no = 0)` |  |
| `SetEntityCollision` | `(entity, yes/no, yes/no = 1)` |  |
| `SetEntityCompletelyDisableCollision` | `(entity, yes/no = 0, yes/no = 0)` |  |
| `SetEntityCoords` | `(entity, x, y, z, yes/no = 0, yes/no = 0, yes/no = 0, yes/no = 1)` | `SetEntityCoords(it, at.x, at.y, at.z, false, false, false, false)` |
| `SetEntityCoordsAndHeading` | `(entity, x, y, z = 0, heading = 0, yes/no = 0, yes/no = 0, number = 0)` |  |
| `SetEntityCoordsAndHeadingNoOffset` | `(entity, x, y, z = 0, heading = 0, yes/no = 0, yes/no = 0, number = 0)` |  |
| `SetEntityCoordsNoOffset` | `(entity, x, y, z, yes/no = 0, yes/no = 0, yes/no = 0)` |  |
| `SetEntityCoordsNoOffsetDeferred` | `(entity, x, y, z = 0, yes/no = 0, yes/no = 0, yes/no = 0, number = 0)` |  |
| `SetEntityCustomPickupRadius` | `(entity, yes/no = 0)` |  |
| `SetEntityDisableFire` | `(entity, yes/no = 0)` |  |
| `SetEntityDynamic` | `(entity, yes/no = 0)` |  |
| `SetEntityFadeIn` | `(entity)` |  |
| `SetEntityFlagSuppressShadow` | `(entity, yes/no = 0)` |  |
| `SetEntityForNullConvPed` | `(whole or name = 0, hash = 0, entity)` |  |
| `SetEntityFullyLooted` | `(entity, yes/no = 0)` |  |
| `SetEntityHasGravity` | `(entity, yes/no = 0)` |  |
| `SetEntityHeading` | `(entity, heading)` | `SetEntityHeading(it, turn)` |
| `SetEntityHealth` | `(entity, whole)` | `if test.wait(3000) then SetEntityHealth(who, 0) end` |
| `SetEntityInitialVelocity` | `(entity, x, y, z = 0)` |  |
| `SetEntityInvincible` | `(entity, yes/no)` |  |
| `SetEntityIsTargetPriority` | `(entity, yes/no = 0)` |  |
| `SetEntityLights` | `(entity)` |  |
| `SetEntityLightsEnabled` | `(entity, yes/no = 0)` |  |
| `SetEntityListMenuHighlight` | `(whole or name = 0)` |  |
| `SetEntityLoadCollisionFlag` | `(entity, yes/no = 0)` |  |
| `SetEntityLockonPointOffset` | `(entity, x, y, z = 0)` |  |
| `SetEntityLodDist` | `(entity, whole or name = 0)` |  |
| `SetEntityMaxHealth` | `(entity, whole)` |  |
| `SetEntityMaxSpeed` | `(entity, number = 0)` |  |
| `SetEntityNoCollisionEntity` | `(entity, entity, yes/no = 0)` |  |
| `SetEntityNoweapondecals` | `(entity, yes/no = 0)` |  |
| `SetEntityOnlyDamagedByPlayer` | `(entity, yes/no = 0)` |  |
| `SetEntityOnlyDamagedByRelationshipGroup` | `(entity, yes/no = 0, hash = 0)` |  |
| `SetEntityProofs` | `(entity, whole or name = 0, yes/no = 0)` |  |
| `SetEntityRenderScorched` | `(entity, yes/no = 0)` |  |
| `SetEntityRotation` | `(entity, x, y, z in degrees, whole = 2, yes/no = 1)` | `turns(test, 2500, function() SetEntityRotation(it, 0.0, 45.0, 0.0, 2, true) end, function() SetEntityRotation(it, 0.0, 0.0, 0.0, 2, true) end)` |
| `SetEntityRotationParallelToLine` | `(entity, x, y, z = 0, x, y, z = 0, yes/no = 0)` |  |
| `SetEntityShouldFreezeWaitingOnCollision` | `(entity, yes/no = 0)` |  |
| `SetEntityThreatTier` | `(entity, whole or name = 0, yes/no = 0)` |  |
| `SetEntityTrafficlightOverride` | `(entity, whole or name = 0)` |  |
| `SetEntityVelocity` | `(entity, x, y, z)` | `turns(test, 3000, function() SetEntityVelocity(it, 0.0, 0.0, 5.0) end)` |
| `SetEntityVisible` | `(entity, yes/no)` | `turns(test, 2000, function() SetEntityVisible(it, false) end, function() SetEntityVisible(it, true) end)` |
| `SetEventTrackerForPed` | `(entity, whole or name = 0, whole or name = 0)` |  |
| `SetEveryoneIgnorePlayer` | `(player, yes/no = 0)` |  |
| `SetFarDrawVehicles` | `(yes/no = 0)` |  |
| `SetFleeingVehiclesUseSwitchedOffNodes` | `(yes/no = 0)` |  |
| `SetFocusArea` |  |  |
| `SetFocusEntity` | `(entity)` |  |
| `SetFocusPosAndVel` | `(x, y, z = 0, x, y, z = 0)` |  |
| `SetFollowPedCamViewMode` | `(whole or name = 0)` | `test.later(function() SetFollowPedCamViewMode(1) end)` |
| `SetForceFootstepUpdate` | `(entity, whole or name = 0)` |  |
| `SetForceHdVehicle` | `(entity, yes/no = 0)` |  |
| `SetForceObjectThisFrame` | `(x, y, z = 0, number = 0)` |  |
| `SetForceVehicleEngineDamageByBullet` | `(entity, yes/no = 0)` |  |
| `SetForkliftForkHeight` | `(entity, number = 0)` |  |
| `SetFormationAutoAssignPosition` | `(entity, yes/no = 0)` |  |
| `SetGameplayCamMaxMotionBlurStrengthThisUpdate` | `(number = 0)` |  |
| `SetGameplayCamShakeAmplitude` | `(number = 0)` |  |
| `SetGrassCullSphere` | `(entity, number = 0, yes/no = 0) -> yes/no` |  |
| `SetGravityLevel` | `(whole or name = 0)` |  |
| `SetGroupFormation` | `(entity, whole or name = 0)` |  |
| `SetGroupFormationSpacing` | `(entity, number = 0, number = 0, number = 0)` |  |
| `SetGroupSeparationRange` | `(entity, number = 0)` |  |
| `SetHdArea` | `(x, y, z = 0, number = 0)` |  |
| `SetHealthRechargeMultiplier` | `(entity, number = 0)` |  |
| `SetHeliBladesFullSpeed` | `(entity)` |  |
| `SetHeliBladesSpeed` | `(entity, number = 0)` |  |
| `SetHeliResistToExplosion` | `(entity, yes/no = 0)` |  |
| `SetHornEnabled` | `(entity, yes/no = 0)` |  |
| `SetIkTarget` | `(entity, whole or name = 0, entity = 0, whole or name = 0, x, y, z = 0, whole or name = 0, whole or name = 0, whole or name = 0)` |  |
| `SetInputExclusive` | `(whole or name = 0, hash = 0)` |  |
| `SetInteriorActive` | `(whole or name = 0, whole or name = 0)` |  |
| `SetInterval` |  |  |
| `SetIsScriptedSpeechDisabled` | `(entity, yes/no = 0)` |  |
| `SetItemInteractionState` | `(entity, hash = 0, number = 0)` |  |
| `SetLightsColorForEntity` | `(entity, whole or name = 0, whole or name = 0, whole or name = 0)` |  |
| `SetLightsIntensityForEntity` | `(entity, number = 0)` |  |
| `SetLootingFlag` | `(entity, whole or name = 0, yes/no = 0)` |  |
| `SetMaterialFillLevelForEntity` | `(entity, whole or name = 0, whole or name = 0, number = 0)` |  |
| `SetMaxWantedLevel` | `(whole)` |  |
| `SetMaxWantedLevel2` | `(whole or name = 0)` |  |
| `SetMillisecondsPerGameMinute` | `(whole or name = 0)` |  |
| `SetMinimapFowRevealCoordinate` | `(x, y, z = 0, hash = 0)` |  |
| `SetMinimapFowShouldUpdate` | `(yes/no = 0, hash = 0)` |  |
| `SetMinimapHideFow` | `(yes/no = 0)` |  |
| `SetMinimapZone` | `(hash = 0)` |  |
| `SetMissionTrainCoords` | `(entity, x, y, z = 0, number = 0)` |  |
| `SetMobilePhoneStateForPed` | `(entity, whole)` |  |
| `SetModelAsNoLongerNeeded` | `(model)` |  |
| `SetMountedWeaponTarget` | `(entity, entity = 0, entity = 0, x, y, z = 0)` |  |
| `SetNewWaypoint` |  | `SetNewWaypoint(at.x, at.y)` |
| `SetNewWaypointAtCoord` | `(number, number, number, whole = 0)` |  |
| `SetNextDesiredMoveState` | `(entity, number = 0)` |  |
| `SetNightvision` | `(yes/no = 0)` | `test.later(function() SetNightvision(false) end)` |
| `SetNoLoadingScreen` | `(yes/no = 0)` |  |
| `SetNotificationMessage` |  |  |
| `SetNotificationTextEntry` |  |  |
| `SetNuiFocus` |  |  |
| `SetNuiFocusKeepInput` |  |  |
| `SetNuiZindex` |  |  |
| `SetObjectAllowLowLodBuoyancy` | `(entity, yes/no = 0)` |  |
| `SetObjectAsNoLongerNeeded` |  |  |
| `SetObjectBreakScale` | `(entity, number = 0)` |  |
| `SetObjectBurnLevel` | `(entity, number = 0, yes/no = 0)` |  |
| `SetObjectForceVehiclesToAvoid` | `(entity, yes/no = 0)` |  |
| `SetObjectGlowInSameTeam` | `(entity, number = 0)` |  |
| `SetObjectInteractionPreset` | `(entity, whole or name = 0)` |  |
| `SetObjectKickable` | `(entity, yes/no = 0)` |  |
| `SetObjectPhysicsParams` | `(entity, number = 0, number = 0, x, y, z = 0, x, y, z = 0, number = 0, number = 0, number = 0)` |  |
| `SetObjectSpeedBoostAmount` | `(entity, yes/no = 0)` |  |
| `SetObjectTakesDamageFromCollidingWithBuildings` | `(entity, yes/no = 0)` |  |
| `SetObjectTargettable` | `(entity, yes/no = 0)` |  |
| `SetObjectTargettableFocus` | `(entity, yes/no = 0, yes/no = 0)` |  |
| `SetObjectTintIndex` | `(entity, whole or name = 0)` |  |
| `SetParkedVehicleDensityMultiplierThisFrame` | `(number)` |  |
| `SetParticleFxBulletImpactScale` | `(number = 0)` |  |
| `SetParticleFxLoopedAlpha` | `(whole or name = 0, number = 0)` |  |
| `SetParticleFxLoopedColour` | `(whole or name = 0, number = 0, number = 0, number = 0, anything = 0)` |  |
| `SetParticleFxLoopedEmitterSize` | `(whole or name = 0, yes/no = 0, entity)` |  |
| `SetParticleFxLoopedEvolution` | `(whole or name = 0, whole or name = 0, number = 0, anything = 0)` |  |
| `SetParticleFxLoopedFarClipDist` | `(whole or name = 0, number = 0)` |  |
| `SetParticleFxLoopedOffsets` | `(whole or name = 0, x, y, z = 0, x, y, z in degrees = 0)` |  |
| `SetParticleFxLoopedScale` | `(whole or name = 0, number = 0)` |  |
| `SetParticleFxNonLoopedAlpha` | `(number = 0)` |  |
| `SetParticleFxNonLoopedColour` | `(number = 0, number = 0, number = 0)` |  |
| `SetParticleFxOverride` | `(whole or name = 0, whole or name = 0)` |  |
| `SetPausemapCoordsWithRadius` | `(x, y, z = 0, number = 0, yes/no = 0)` |  |
| `SetPedAccuracy` | `(entity, whole or name = 0)` |  |
| `SetPedActivateWoundEffect` | `(entity, whole or name = 0, whole or name = 0, x, y, z = 0, x, y, z = 0, number = 0)` |  |
| `SetPedActivePlayerType` | `(entity, hash = 0)` |  |
| `SetPedAlertness` | `(entity, whole or name = 0)` |  |
| `SetPedAmmo` |  |  |
| `SetPedAmmoByType` | `(entity, hash = 0, whole or name = 0, hash = 0)` |  |
| `SetPedArmour` | `(entity, number)` |  |
| `SetPedAsGroupLeader` | `(entity, entity, yes/no = 0)` |  |
| `SetPedAsGroupMember` | `(entity, entity)` |  |
| `SetPedAsNoLongerNeeded` | `(entity)` |  |
| `SetPedBlackboardBool` | `(entity, whole or name = 0, yes/no = 0, whole or name = 0)` |  |
| `SetPedBlackboardFloat` | `(entity, whole or name = 0, number = 0, whole or name = 0)` |  |
| `SetPedBlackboardHash` | `(entity, whole or name = 0, whole or name = 0, whole or name = 0)` |  |
| `SetPedBlackboardInt` | `(entity, whole or name = 0, whole or name = 0, whole or name = 0)` |  |
| `SetPedBoundsOrientation` | `(entity, number = 0)` |  |
| `SetPedBrawlingStyle` | `(entity, hash = 0)` |  |
| `SetPedCanArmIk` | `(entity, yes/no = 0)` |  |
| `SetPedCanBeDraggedOut` | `(entity, yes/no = 0)` |  |
| `SetPedCanBeIncapacitated` | `(entity, yes/no = 0)` |  |
| `SetPedCanBeKnockedOffVehicle` | `(entity, whole or name = 0)` |  |
| `SetPedCanBeLassoed` | `(entity, yes/no = 0)` |  |
| `SetPedCanBeTargetedWhenInjured` | `(entity, yes/no = 0)` |  |
| `SetPedCanHeadIk` | `(entity, yes/no = 0)` |  |
| `SetPedCanPlayAmbientAnims` | `(entity, yes/no)` |  |
| `SetPedCanPlayAmbientBaseAnims` | `(entity, yes/no = 0)` |  |
| `SetPedCanPlayGestureAnims` | `(entity, yes/no = 0, whole or name = 0)` |  |
| `SetPedCanRagdoll` | `(entity, yes/no)` |  |
| `SetPedCanRagdollFromPlayerImpact` | `(entity, yes/no = 0)` |  |
| `SetPedCanTeleportToGroupLeader` | `(entity, entity, yes/no = 0)` |  |
| `SetPedCanUseAutoConversationLookat` | `(entity, yes/no = 0)` |  |
| `SetPedCapsule` | `(entity, number = 0, yes/no = 0)` |  |
| `SetPedChanceOfFiringBlanks` | `(entity, number = 0, number = 0)` |  |
| `SetPedCombatAbility` | `(entity, whole or name = 0)` |  |
| `SetPedCombatAttributeHash` | `(entity, hash = 0)` |  |
| `SetPedCombatAttributes` | `(entity, whole, yes/no)` |  |
| `SetPedCombatBehaviour` | `(entity, hash = 0)` |  |
| `SetPedCombatMovement` | `(entity, whole or name = 0)` |  |
| `SetPedCombatRange` | `(entity, whole or name = 0)` |  |
| `SetPedCombatStyle` | `(entity, hash = 0, whole or name = 0, number = 0)` |  |
| `SetPedCombatStyleMod` | `(entity, hash = 0, number = 0)` |  |
| `SetPedComponentVariation` |  | `SetPedComponentVariation(me(), 4, number, 0, 0)` |
| `SetPedConfigFlag` | `(entity, whole, yes/no)` |  |
| `SetPedCoordsKeepVehicle` |  |  |
| `SetPedCurrentWeaponVisible` | `(entity, yes/no, yes/no = 1, yes/no = 1)` |  |
| `SetPedDamageCleanliness` | `(entity, whole or name = 0)` |  |
| `SetPedDefaultComponentVariation` |  |  |
| `SetPedDefensiveAreaDirection` | `(entity, x, y, z = 0, yes/no = 0)` |  |
| `SetPedDefensiveAreaVolume` | `(entity, whole or name = 0, yes/no = 0, yes/no = 0, yes/no = 0)` |  |
| `SetPedDefensiveSphereAttachedToEntity` | `(entity, entity, x, y, z = 0, number = 0, yes/no = 0, yes/no = 0)` |  |
| `SetPedDensityMultiplierThisFrame` | `(number)` |  |
| `SetPedDesiredHeading` | `(entity, heading = 0)` |  |
| `SetPedDesiredLocoMotionType` | `(entity, whole or name = 0)` |  |
| `SetPedDesiredMoveBlendRatio` | `(entity, number = 0)` |  |
| `SetPedDesiresGroup` | `(entity, yes/no = 0)` |  |
| `SetPedDiesWhenInjured` | `(entity, yes/no)` |  |
| `SetPedDropsWeapon` | `(entity)` |  |
| `SetPedDropsWeaponsWhenDead` | `(entity, whole or name = 0, yes/no = 0)` |  |
| `SetPedDrunkness` | `(entity, yes/no = 0, number = 0)` |  |
| `SetPedEmissiveScale` | `(entity, number = 0)` |  |
| `SetPedEnableWeaponBlocking` | `(entity, yes/no = 0)` |  |
| `SetPedFiringPattern` | `(entity, hash = 0)` |  |
| `SetPedFleeAttributes` | `(entity, whole, yes/no)` |  |
| `SetPedGravity` | `(entity, yes/no = 0)` |  |
| `SetPedGroupMemberPassengerIndex` | `(entity, whole or name = 0)` |  |
| `SetPedHeadshotDamageMultiplier` | `(entity, number = 0)` |  |
| `SetPedHealthConfig` | `(entity, hash = 0)` |  |
| `SetPedIncapacitationFlags` | `(entity, whole or name = 0, yes/no = 0)` |  |
| `SetPedInfiniteAmmo` | `(entity, yes/no = 0, hash = 0)` |  |
| `SetPedInfiniteAmmoClip` | `(entity, yes/no = 0)` |  |
| `SetPedInteractionPersonality` | `(entity, hash = 0)` |  |
| `SetPedIntoVehicle` | `(entity, entity, whole = -1)` | `SetPedIntoVehicle(me(), it, -1)` |
| `SetPedIsDrunk` | `(entity, yes/no = 0)` |  |
| `SetPedIsIgnoredByAutoOpenDoors` | `(entity, yes/no = 0)` |  |
| `SetPedKeepTask` | `(entity, yes/no = 0)` |  |
| `SetPedLassoHogtieFlag` | `(entity, whole or name = 0, yes/no = 0)` |  |
| `SetPedLawBehaviour` | `(entity, whole or name = 0)` |  |
| `SetPedLegIkMode` | `(entity, whole or name = 0)` |  |
| `SetPedMaxHealth` | `(entity, whole)` |  |
| `SetPedMaxMoveBlendRatio` | `(entity, number = 0)` |  |
| `SetPedMaxTimeInWater` | `(entity, number = 0)` |  |
| `SetPedMaxTimeUnderwater` | `(entity, number = 0)` |  |
| `SetPedMeleeAction` | `(entity, hash = 0) -> yes/no` |  |
| `SetPedMinMoveBlendRatio` | `(entity, number = 0)` |  |
| `SetPedMoney` | `(entity, whole)` |  |
| `SetPedMoveRateOverride` | `(entity, number)` |  |
| `SetPedOffTransportSeat` | `(entity, whole or name = 0)` |  |
| `SetPedOwnsAnimal` | `(entity, entity, whole or name = 0)` |  |
| `SetPedPathClimbCostModifier` | `(entity, anything = 0)` |  |
| `SetPedPersonality` | `(entity, hash = 0)` |  |
| `SetPedPlaysHeadOnHornAnimWhenDiesInVehicle` | `(entity, anything = 0)` |  |
| `SetPedPropIndex` |  | `SetPedPropIndex(me(), 0, number, 0, true)` |
| `SetPedRagdollBoneScale` | `(entity, whole or name = 0, x, y, z = 0)` |  |
| `SetPedRelationshipGroupDefaultHash` | `(entity, hash = 0)` |  |
| `SetPedRelationshipGroupHash` | `(entity, hash)` |  |
| `SetPedShootRate` | `(entity, whole or name = 0)` |  |
| `SetPedShouldIgnoreAvoidanceVolumes` | `(entity, whole or name = 0)` |  |
| `SetPedShouldPlayCombatScenarioExit` | `(entity, x, y, z = 0, whole or name = 0) -> yes/no` |  |
| `SetPedShouldPlayDirectedNormalScenarioExit` | `(entity, x, y, z = 0) -> yes/no` |  |
| `SetPedShouldPlayEmotionalScenarioExit` | `(entity, x, y, z = 0, whole or name = 0) -> yes/no` |  |
| `SetPedShouldPlayFleeScenarioExit` | `(entity, x, y, z = 0, whole or name = 0) -> yes/no` |  |
| `SetPedShouldPlayImmediateScenarioExit` | `(entity)` |  |
| `SetPedShouldPlayNormalScenarioExit` | `(entity)` |  |
| `SetPedShouldPlayQuickScenarioExit` | `(entity, x, y, z = 0, whole or name = 0) -> yes/no` |  |
| `SetPedSphereDefensiveArea` | `(entity, x, y, z = 0, number = 0, yes/no = 0, yes/no = 0, yes/no = 0)` |  |
| `SetPedSweat` | `(entity, number = 0)` |  |
| `SetPedTargetActionDisableFlag` | `(entity, whole or name = 0)` |  |
| `SetPedTargetLossResponse` | `(entity, whole or name = 0)` |  |
| `SetPedToPlayerWeaponDamageModifier` | `(entity, number = 0)` |  |
| `SetPedToRagdoll` |  |  |
| `SetPedToRagdollWithFall` |  |  |
| `SetPedUpperBodyDamageOnly` | `(entity, yes/no = 0)` |  |
| `SetPedUseTransportSeatPreference` | `(entity, entity, whole or name = 0, whole or name = 0, whole or name = 0)` |  |
| `SetPedUsingActionMode` | `(entity, yes/no = 0, whole or name = 0)` |  |
| `SetPedVoiceVolume` | `(entity, number = 0)` |  |
| `SetPedWallaDensity` | `(number = 0, number = 0)` |  |
| `SetPedWeaponAttachPointVisibility` | `(entity, whole or name = 0, yes/no = 0)` |  |
| `SetPedWetnessAmount` | `(entity, number = 0)` |  |
| `SetPedWetnessEnabledThisFrame` | `(entity)` |  |
| `SetPedWetnessHeight` | `(entity, number = 0)` |  |
| `SetPerscharOutfit` | `(hash = 0, hash = 0)` |  |
| `SetPerscharSchedule` | `(hash = 0, whole or name = 0)` |  |
| `SetPetrolLevelFraction` | `(entity, number = 0)` |  |
| `SetPickupHiddenWhenUncollectable` | `(entity, yes/no = 0)` |  |
| `SetPickupNotLootable` | `(entity, yes/no = 0)` |  |
| `SetPickupRopeLengthForCargobob` | `(entity, number = 0, number = 0, yes/no = 0)` |  |
| `SetPlaneTurbulenceMultiplier` | `(entity, number = 0, yes/no = 0)` |  |
| `SetPlayerActionPaused` | `(player, yes/no = 0)` |  |
| `SetPlayerAngry` | `(entity, whole or name = 0)` |  |
| `SetPlayerCanLeaveParachuteSmokeTrail` | `(player, yes/no = 0)` |  |
| `SetPlayerCanPickupHat` | `(player, yes/no = 0)` |  |
| `SetPlayerControl` | `(player, yes/no, whole = 0)` |  |
| `SetPlayerDeadEyeAuraByHash` | `(player, whole or name = 0, hash = 0)` |  |
| `SetPlayerDefenseTypeModifier` | `(player, whole or name = 0, number = 0)` |  |
| `SetPlayerForcedAim` | `(player, yes/no = 0, entity = 0, whole or name = 0, yes/no = 0, yes/no = 0)` |  |
| `SetPlayerForcedZoom` | `(player, yes/no = 0)` |  |
| `SetPlayerGreetDisabledForPed` | `(entity, whole or name = 0, whole or name = 0)` |  |
| `SetPlayerHealthRechargeMultiplier` | `(player, number)` |  |
| `SetPlayerInvincible` | `(player, yes/no = 0)` |  |
| `SetPlayerLocalAccuracyFloorModifier` | `(player, number = 0)` |  |
| `SetPlayerModel` |  |  |
| `SetPlayerNoiseMultiplier` | `(player, number = 0)` |  |
| `SetPlayerOutfit` |  |  |
| `SetPlayerOutfitItem` |  |  |
| `SetPlayerOutfitPiece` |  |  |
| `SetPlayerParachuteSmokeTrailColor` | `(player, whole or name = 0, whole or name = 0, whole or name = 0)` |  |
| `SetPlayerShortSwitchStyle` | `(whole or name = 0)` |  |
| `SetPlayerSimulateAiming` | `(player, yes/no = 0)` |  |
| `SetPlayerSwitchEstablishingShot` | `(whole or name = 0)` |  |
| `SetPlayerSwitchOutro` | `(x, y, z = 0, x, y, z in degrees = 0, number = 0, number = 0, whole or name = 0)` |  |
| `SetPlayerTargetabilityOfEntity` | `(entity, whole or name = 0)` |  |
| `SetPlayerTargetingMode` | `(whole or name = 0, yes/no = 0)` |  |
| `SetPlayerVehicleDefenseModifier` | `(player, number = 0)` |  |
| `SetPlayerWantedLevel` |  |  |
| `SetPlayerWantedLevelNoDrop` |  |  |
| `SetPlayerWantedLevelNow` |  |  |
| `SetPoliceIgnorePlayer` | `(player, yes/no)` |  |
| `SetPopControlSphereThisFrame` | `(x, y, z = 0, number = 0, anything = 0)` |  |
| `SetPortalSettingsOverride` | `(whole or name = 0, whole or name = 0)` |  |
| `SetPositionForNullConvPed` | `(whole or name = 0, whole or name = 0, x, y, z = 0)` |  |
| `SetRadarZoom` | `(whole or name = 0)` |  |
| `SetRadarZoomToDistance` | `(number = 0)` |  |
| `SetRagdollBlockingFlags` | `(entity, whole or name = 0)` |  |
| `SetRain` | `(number = 0)` |  |
| `SetRandomBoats` | `(yes/no = 0)` |  |
| `SetRandomTrains` | `(yes/no = 0)` |  |
| `SetRandomVehicleDensityMultiplierThisFrame` | `(number)` |  |
| `SetRandomWeatherType` | `(yes/no = 0, anything = 0)` |  |
| `SetRelationshipBetweenGroups` | `(whole, hash, hash)` |  |
| `SetRelationshipGroupAffectsWantedLevel` | `(hash = 0, yes/no = 0)` |  |
| `SetRemovePedNetworked` | `(entity, whole or name = 0)` |  |
| `SetResourceKvp` |  |  |
| `SetResourceKvpFloat` |  |  |
| `SetResourceKvpFloatNoSync` |  |  |
| `SetResourceKvpInt` |  |  |
| `SetResourceKvpIntNoSync` |  |  |
| `SetResourceKvpNoSync` |  |  |
| `SetRichPresence` |  |  |
| `SetScenarioGroupEnabledHash` | `(hash = 0, yes/no = 0)` |  |
| `SetScenarioPedDensityMultiplierThisFrame` | `(number)` |  |
| `SetScriptGfxDrawOrder` | `(whole or name = 0)` |  |
| `SetScriptRenderTargetOnEntity` | `(entity, whole, whole) -> whole` |  |
| `SetScriptedAnimSeatOffset` | `(entity, number = 0)` |  |
| `SetSequenceToRepeat` | `(whole or name = 0, whole or name = 0)` |  |
| `SetShowInfoCard` | `(whole or name = 0, yes/no = 0)` |  |
| `SetSirenBypassMpDriverCheck` | `(entity, yes/no = 0)` |  |
| `SetSirenWithNoDriver` | `(entity, yes/no = 0)` |  |
| `SetSnow` | `(number = 0)` |  |
| `SetSpecialAbilityMultiplier` | `(number = 0)` |  |
| `SetSpecialAbilityType` | `(player, whole or name = 0, whole or name = 0)` |  |
| `SetSpecialFlightModeRatio` | `(entity, number = 0)` |  |
| `SetStagedPedFlag` | `(entity)` |  |
| `SetStaminaDepletionMultiplier` | `(entity, number = 0)` |  |
| `SetStaminaRechargeMultiplier` | `(entity, number = 0)` |  |
| `SetStateBagValue` |  |  |
| `SetStreaming` | `(yes/no = 0)` |  |
| `SetStuntJumpsCanTrigger` | `(yes/no = 0)` |  |
| `SetTaskVehicleChaseBehaviorFlag` | `(entity, whole or name = 0, yes/no = 0)` |  |
| `SetTaskVehicleChaseIdealPursuitDistance` | `(entity, number = 0)` |  |
| `SetTeamCarriableEntity` | `(entity, whole or name = 0)` |  |
| `SetTextCentre` |  |  |
| `SetTextColor` |  |  |
| `SetTextColour` |  | `SetTextColour(255, 205, 70, 255)` |
| `SetTextComponentFormat` |  |  |
| `SetTextDropShadow` |  |  |
| `SetTextDropshadow` |  |  |
| `SetTextEdge` |  |  |
| `SetTextEntry` |  | `SetTextEntry('STRING')` |
| `SetTextEntry_2` |  |  |
| `SetTextFont` |  | `SetTextFont(4)` |
| `SetTextJustification` |  |  |
| `SetTextLeading` |  |  |
| `SetTextOutline` |  |  |
| `SetTextProportional` |  |  |
| `SetTextRenderId` | `(whole or name = 0)` |  |
| `SetTextRightJustify` |  |  |
| `SetTextScale` |  | `SetTextScale(0.0, 0.7)` |
| `SetTextWrap` |  |  |
| `SetTimeScale` | `(number = 0)` | `test.later(function() SetTimeScale(1.0) end)` |
| `SetTimecycleModifier` | `(whole or name = 0)` |  |
| `SetTimecycleModifierStrength` | `(number = 0)` |  |
| `SetTimeout` |  |  |
| `SetTotalPedDamageFromAi` | `(entity, number = 0)` |  |
| `SetTrackedPointInfo` | `(whole or name = 0, x, y, z = 0, number = 0)` |  |
| `SetTrailerLegsRaised` | `(entity)` |  |
| `SetTrainCruiseSpeed` | `(entity, number = 0)` |  |
| `SetTrainDestructionEnabled` | `(entity, yes/no = 0)` |  |
| `SetTrainLeaveStation` | `(entity)` |  |
| `SetTrainSpeed` | `(entity, number = 0)` |  |
| `SetTrainStopsForStations` | `(entity, yes/no = 0)` |  |
| `SetTransformRateForAnimation` | `(entity, number = 0)` |  |
| `SetTransitionOutOfTimecycleModifier` | `(number = 0)` |  |
| `SetTransitionTimecycleModifier` | `(whole or name = 0, number = 0)` |  |
| `SetTransportConfigFlag` | `(entity, whole or name = 0, yes/no = 0)` |  |
| `SetVehHasNormalRadio` | `(entity)` |  |
| `SetVehRadioStation` |  |  |
| `SetVehicleActAsIfHasSirenOn` | `(entity, yes/no = 0)` |  |
| `SetVehicleActAsIfHighSpeedForFragSmashing` | `(entity, yes/no = 0)` |  |
| `SetVehicleActiveDuringPlayback` | `(entity, yes/no = 0)` |  |
| `SetVehicleActiveForPedNavigation` | `(entity, whole or name = 0)` |  |
| `SetVehicleAiCanUseExclusiveSeats` | `(entity, yes/no = 0)` |  |
| `SetVehicleAlarm` | `(entity, yes/no = 0)` |  |
| `SetVehicleAllowHomingMissleLockon` | `(entity, yes/no = 0)` |  |
| `SetVehicleAllowHomingMissleLockonSynced` | `(entity, yes/no = 0)` |  |
| `SetVehicleAllowNoPassengersLockon` | `(entity, yes/no = 0)` |  |
| `SetVehicleAsNoLongerNeeded` | `(entity)` |  |
| `SetVehicleAutomaticallyAttaches` | `(entity, yes/no = 0, yes/no = 0)` |  |
| `SetVehicleBodyHealth` | `(entity, number)` |  |
| `SetVehicleBrake` | `(entity, number = 0)` |  |
| `SetVehicleBrakeLights` | `(entity, yes/no)` |  |
| `SetVehicleBurnout` | `(entity, yes/no = 0)` |  |
| `SetVehicleCanBeTargetted` | `(entity, yes/no = 0)` |  |
| `SetVehicleCanBeUsedByFleeingPeds` | `(entity, yes/no = 0)` |  |
| `SetVehicleCanBeVisiblyDamaged` | `(entity, yes/no = 0)` |  |
| `SetVehicleCanBreak` | `(entity, yes/no = 0)` |  |
| `SetVehicleCanDeformWheels` | `(entity, yes/no = 0)` |  |
| `SetVehicleCanEngineMissfire` | `(entity, yes/no = 0)` |  |
| `SetVehicleCanLeakOil` | `(entity, yes/no = 0)` |  |
| `SetVehicleCanLeakPetrol` | `(entity, yes/no = 0)` |  |
| `SetVehicleCheatPowerIncrease` | `(entity, number = 0)` |  |
| `SetVehicleColours` |  |  |
| `SetVehicleConversationsPersist` | `(yes/no = 0, yes/no = 0, yes/no = 0)` |  |
| `SetVehicleCustomPrimaryColour` |  | `turns(test, 3000, function() SetVehicleCustomPrimaryColour(it, 220, 20, 20) end, function() SetVehicleCustomPrimaryColour(it, 20, 180, 40) end)` |
| `SetVehicleCustomSecondaryColour` |  |  |
| `SetVehicleDamageScales` | `(entity, yes/no = 0, yes/no = 0, yes/no = 0, yes/no = 0)` |  |
| `SetVehicleDensityMultiplierThisFrame` | `(number)` |  |
| `SetVehicleDirtLevel` | `(entity, number)` | `turns(test, 4000, function() SetVehicleDirtLevel(it, 15.0) end, function() SetVehicleDirtLevel(it, 0.0) end)` |
| `SetVehicleDisableHeightMapAvoidance` | `(entity, yes/no = 0)` |  |
| `SetVehicleDisableTowing` | `(entity, yes/no = 0)` |  |
| `SetVehicleDoorBroken` | `(entity, whole, yes/no = 0)` |  |
| `SetVehicleDoorControl` | `(entity, whole or name = 0, whole or name = 0, number = 0)` |  |
| `SetVehicleDoorLatched` | `(entity, whole or name = 0, yes/no = 0, yes/no = 0, yes/no = 0)` |  |
| `SetVehicleDoorOpen` | `(entity, whole, yes/no = 0, yes/no = 0)` | `turns(test, 3000, function() SetVehicleDoorOpen(it, 0, false, false) end, function() SetVehicleDoorShut(it, 0, false) end)` |
| `SetVehicleDoorOpenForPathfinder` | `(entity, whole or name = 0, yes/no = 0)` |  |
| `SetVehicleDoorShut` | `(entity, whole, yes/no = 0)` | `turns(test, 3000, function() SetVehicleDoorOpen(it, 0, false, false) end, function() SetVehicleDoorShut(it, 0, false) end)` |
| `SetVehicleDoorsLocked` | `(entity, whole)` |  |
| `SetVehicleDoorsLockedForAllPlayers` |  |  |
| `SetVehicleDoorsShut` | `(entity, yes/no = 0)` | `turns(test, 4000, function() for door = 0, 3 do SetVehicleDoorOpen(it, door, false, false) end end, function() SetVehicleDoorsShut(it, false) end)` |
| `SetVehicleEngineCanDegrade` | `(entity, yes/no = 0)` |  |
| `SetVehicleEngineHealth` | `(entity, number)` |  |
| `SetVehicleEngineOn` | `(entity, yes/no, yes/no = 1, yes/no = 0)` | `SetVehicleEngineOn(it, true, true, false)` |
| `SetVehicleEnginePowerMultiplier` |  |  |
| `SetVehicleEngineTorqueMultiplier` |  |  |
| `SetVehicleExclusiveDriver` | `(entity, entity, whole = 0)` |  |
| `SetVehicleExplodesOnHighExplosionDamage` | `(entity, yes/no = 0)` |  |
| `SetVehicleExtendedRemovalRange` | `(entity, whole or name = 0)` |  |
| `SetVehicleExtra` | `(entity, whole or name = 0, yes/no = 0)` |  |
| `SetVehicleFixed` | `(entity)` | `turns(test, 5000, function() SetVehicleTyreBurst(it, 0, true, 1000.0) end, function() SetVehicleFixed(it) end)` |
| `SetVehicleForwardSpeed` | `(entity, number, yes/no = 0)` | `SetVehicleForwardSpeed(it, 0.0)` |
| `SetVehicleFrictionOverride` | `(entity, number = 0)` |  |
| `SetVehicleFuelLevel` |  |  |
| `SetVehicleFullbeam` | `(entity, yes/no)` | `turns(test, 3000, function() SetVehicleFullbeam(it, true) end, function() SetVehicleFullbeam(it, false) end)` |
| `SetVehicleGravity` | `(entity, yes/no = 0)` |  |
| `SetVehicleHandbrake` | `(entity, yes/no)` |  |
| `SetVehicleHasBeenOwnedByPlayer` | `(entity, yes/no)` |  |
| `SetVehicleHasMutedSirens` | `(entity, yes/no = 0)` |  |
| `SetVehicleHasStrongAxles` | `(entity, yes/no = 0)` |  |
| `SetVehicleHasUnbreakableLights` | `(entity, yes/no = 0)` |  |
| `SetVehicleHeadlightShadows` | `(entity, yes/no = 0)` |  |
| `SetVehicleInactiveDuringPlayback` | `(entity, yes/no = 0)` |  |
| `SetVehicleIndicatorLights` | `(entity, yes/no = 0, yes/no = 0)` | `function() SetVehicleIndicatorLights(it, 1, false) SetVehicleIndicatorLights(it, 0, true) end)` |
| `SetVehicleIndividualDoorsLocked` | `(entity, whole, whole)` |  |
| `SetVehicleInfluencesWantedLevel` | `(entity, yes/no = 0)` |  |
| `SetVehicleInteriorlight` | `(entity, yes/no = 0)` |  |
| `SetVehicleIsConsideredByPlayer` | `(entity, yes/no = 0)` |  |
| `SetVehicleIsRacing` | `(entity, yes/no = 0)` |  |
| `SetVehicleIsStolen` | `(entity, yes/no = 0)` |  |
| `SetVehicleIsWanted` | `(entity, yes/no = 0)` |  |
| `SetVehicleKeepEngineOnWhenAbandoned` | `(entity, yes/no)` |  |
| `SetVehicleLightMultiplier` | `(entity, yes/no = 0)` |  |
| `SetVehicleLights` | `(entity, whole)` | `SetVehicleLights(it, 2)` |
| `SetVehicleLimitSpeedWhenPlayerInactive` | `(entity, yes/no = 0)` |  |
| `SetVehicleLivery` | `(entity, whole or name = 0)` |  |
| `SetVehicleLodMultiplier` | `(entity, number = 0)` |  |
| `SetVehicleMaxSpeed` | `(entity, number = 0)` |  |
| `SetVehicleMod` |  |  |
| `SetVehicleModKit` | `(entity, whole or name = 0)` |  |
| `SetVehicleMudLevel` | `(entity, number = 0)` |  |
| `SetVehicleNeedsToBeHotwired` | `(entity, yes/no = 0)` |  |
| `SetVehicleNeonLightEnabled` |  |  |
| `SetVehicleNeonLightsColor` |  |  |
| `SetVehicleNeonLightsColour` |  |  |
| `SetVehicleNoExplosionDamageFromDriver` | `(entity, yes/no = 0)` |  |
| `SetVehicleNotStealableAmbiently` | `(entity, yes/no = 0)` |  |
| `SetVehicleNumberPlateText` |  |  |
| `SetVehicleOnGroundProperly` | `(entity, yes/no = 0, whole or name = 0, yes/no = 0) -> yes/no` |  |
| `SetVehicleOutOfControl` | `(entity, yes/no = 0, yes/no = 0, entity = 0)` |  |
| `SetVehiclePart` | `(entity, hash)` |  |
| `SetVehiclePetrolTankHealth` | `(entity, number)` |  |
| `SetVehiclePopulationBudget` | `(whole or name = 0)` |  |
| `SetVehicleProvidesCover` | `(entity, yes/no = 0, yes/no = 0)` |  |
| `SetVehicleReduceGrip` | `(entity, yes/no = 0)` |  |
| `SetVehicleRoadLinkForced` | `(entity, x, y, z = 0, x, y, z = 0)` |  |
| `SetVehicleSearchlight` | `(entity, yes/no = 0, yes/no = 0, yes/no = 0)` |  |
| `SetVehicleShootAtTarget` | `(entity, entity, entity, yes/no = 0, yes/no = 0)` |  |
| `SetVehicleSiren` | `(entity, yes/no = 0)` |  |
| `SetVehicleStaysFrozenWhenCleanedUp` | `(entity, yes/no = 0)` |  |
| `SetVehicleSteerBias` | `(entity, number)` |  |
| `SetVehicleStopInstantlyWhenPlayerInactive` | `(entity, yes/no = 0)` |  |
| `SetVehicleStrong` | `(entity, yes/no = 0)` |  |
| `SetVehicleTowTruckArmPosition` | `(entity, number = 0)` |  |
| `SetVehicleTurnsToFaceCoord` | `(entity, anything = 0, anything = 0)` |  |
| `SetVehicleTurretSpeedThisFrame` | `(entity, number = 0)` |  |
| `SetVehicleTyreBurst` | `(entity, whole, yes/no = 1, number = 1000)` | `turns(test, 5000, function() SetVehicleTyreBurst(it, 0, true, 1000.0) end, function() SetVehicleFixed(it) end)` |
| `SetVehicleTyreFixed` | `(entity, whole)` |  |
| `SetVehicleTyresCanBurst` | `(entity, yes/no)` |  |
| `SetVehicleUndriveable` | `(entity, yes/no)` | `SetVehicleUndriveable(keep(test, it, 'the car'), true)` |
| `SetVehicleWetLevel` | `(entity, number = 0)` |  |
| `SetVehicleWheelsCanBreak` | `(entity, yes/no = 0)` |  |
| `SetVehicleWheelsCanBreakOffWhenBlowUp` | `(entity, yes/no = 0)` |  |
| `SetVehicleWillForceOtherVehiclesToStop` | `(entity, yes/no = 0)` |  |
| `SetVehicleWillTellOthersToHurry` | `(entity, yes/no = 0)` |  |
| `SetVehicleWindowTint` |  |  |
| `SetVimpDuiOnEntity` |  |  |
| `SetVolumeCoords` | `(whole or name = 0, x, y, z = 0) -> yes/no` |  |
| `SetVolumeRotation` | `(whole or name = 0, x, y, z in degrees = 0) -> yes/no` |  |
| `SetVolumeScale` | `(whole or name = 0, x, y, z = 0) -> yes/no` |  |
| `SetWaitForCollisionsBeforeProbe` | `(entity, yes/no = 0)` |  |
| `SetWantedLevelDifficulty` | `(player, number = 0)` |  |
| `SetWaypointOff` | `()` |  |
| `SetWeatherType` | `(hash = 0, yes/no = 0, yes/no = 0, yes/no = 0, number = 0, yes/no = 0, yes/no = 0)` |  |
| `SetWeatherTypeFrozen` | `(yes/no = 0)` |  |
| `SetWeatherTypeNow` |  |  |
| `SetWeatherTypeNowPersist` |  | `SetWeatherTypeNowPersist('RAIN')` |
| `SetWeatherTypeOverTime` |  |  |
| `SetWeatherTypeOvertimePersist` |  |  |
| `SetWeatherTypePersist` |  |  |
| `SetWheelieEnabled` | `(entity, yes/no = 0)` |  |
| `SetWhistleConfigForPed` | `(entity, whole or name = 0, number = 0)` |  |
| `SetWindDirection` | `(number = 0)` |  |
| `SetWindSpeed` | `(number = 0)` |  |
| `ShakeCam` | `(whole or name = 0, whole or name = 0, number = 0)` |  |
| `ShakeCinematicCam` | `(whole or name = 0, number = 0)` |  |
| `ShakeGameplayCam` | `(hash, number)` | `turns(test, 4000, function() ShakeGameplayCam('HAND_SHAKE', 3.0) end, function() StopGameplayCamShaking(true) end)` |
| `ShakeScriptGlobal` | `(whole or name = 0, number = 0)` |  |
| `ShootSingleBulletBetweenCoords` | `(x, y, z = 0, x, y, z = 0, whole or name = 0, yes/no = 0, hash = 0, entity = 0, yes/no = 0, number = 0, yes/no = 0)` |  |
| `ShootSingleBulletBetweenCoordsIgnoreEntity` | `(x, y, z = 0, x, y, z = 0, whole or name = 0, yes/no = 0, hash = 0, entity = 0, yes/no = 0, number = 0, yes/no = 0, entity = 0, entity = 0)` |  |
| `ShootSingleBulletBetweenCoordsIgnoreEntityNew` | `(x, y, z = 0, x, y, z = 0, whole or name = 0, yes/no = 0, hash = 0, entity = 0, yes/no = 0, number = 0, entity = 0, yes/no = 0, yes/no = 0, yes/no = 0, entity = 0)` |  |
| `ShouldUse24HourClock` | `() -> yes/no` |  |
| `ShouldUseMetricMeasurements` | `() -> yes/no` |  |
| `ShouldUseMetricMeasurements2` | `() -> yes/no` |  |
| `ShouldUseMetricTemperature` | `() -> yes/no` |  |
| `ShouldUseMetricWeight` | `() -> yes/no` |  |
| `ShutdownLoadingScreen` | `()` |  |
| `ShutdownLoadingScreenNui` |  |  |
| `SimulatePlayerInputGait` | `(player, number = 0, whole or name = 0, number = 0, yes/no = 0, yes/no = 0)` |  |
| `SimulatedRouteCreate` | `(x, y, z = 0, x, y, z = 0) -> whole` |  |
| `SimulatedRouteDelete` | `(whole or name = 0)` |  |
| `SimulatedRouteExists` | `(whole or name = 0) -> yes/no` |  |
| `SimulatedRouteGetEta` | `(whole or name = 0) -> number` |  |
| `SimulatedRouteIsLoaded` | `(whole or name = 0) -> yes/no` |  |
| `Sin` |  |  |
| `SkipRadioForward` | `()` |  |
| `SkipTimeInPlaybackRecordedVehicle` | `(entity, number = 0)` |  |
| `SkipToNextScriptedConversationLine` | `(whole or name = 0)` |  |
| `SmashVehicleWindow` | `(entity, whole)` | `if test.wait(1500) then SmashVehicleWindow(it, 0) end` |
| `SpawnpointsCancelSearch` | `()` |  |
| `SpawnpointsGetNumSearchResults` | `() -> whole` |  |
| `SpawnpointsIsSearchActive` | `() -> yes/no` |  |
| `SpawnpointsIsSearchComplete` | `() -> yes/no` |  |
| `SpawnpointsIsSearchFailed` | `() -> yes/no` |  |
| `SpawnpointsStartSearch` | `(x, y, z = 0, number = 0, number = 0, whole or name = 0, number = 0, whole or name = 0, number = 0, number = 0)` |  |
| `SpecialAbilitySetActivate` | `(player, whole or name = 0)` |  |
| `SpecialAbilitySetDisabled` | `(player, whole or name = 0, yes/no = 0)` |  |
| `StartEntityFire` | `(entity, number = 0, whole or name = 0, whole or name = 0)` |  |
| `StartExpensiveSynchronousShapeTestLosProbe` | `(x, y, z, x, y, z, whole = -1, entity = 0, whole = 7) -> whole` |  |
| `StartFindKvp` |  |  |
| `StartPetrolTrailDecals` | `(whole or name = 0, number = 0)` |  |
| `StartPlayerTeleport` | `(player, x, y, z = 0, heading = 0, yes/no = 0, yes/no = 0, yes/no = 0, yes/no = 0, yes/no = 0, anything = 0)` |  |
| `StartScreenEffect` |  |  |
| `StartScriptFire` |  | `turns(test, 8000, function() fire = StartScriptFire(at.x, at.y, at.z - 0.9, 5, false) end, out)` |
| `StartShapeTestBox` | `(x, y, z = 0, x, y, z = 0, x, y, z in degrees = 0, whole or name = 0, whole or name = 0, entity, whole or name = 0) -> whole` |  |
| `StartShapeTestCapsule` | `(x, y, z, x, y, z, number, whole = -1, entity = 0, whole = 7) -> whole` |  |
| `StartShapeTestLosProbe` | `(x, y, z, x, y, z, whole = -1, entity = 0, whole = 7) -> whole` |  |
| `StartShapeTestRay` | `(x, y, z, x, y, z, whole = -1, entity = 0, whole = 7) -> whole` |  |
| `StartShapeTestSweptSphere` | `(x, y, z, x, y, z, number, whole = -1, entity = 0, whole = 7) -> whole` |  |
| `StartVehicleAlarm` | `(entity)` |  |
| `StatIsPlayerVehicleAboveOcean` | `() -> yes/no` |  |
| `StateBagHasKey` |  |  |
| `StopAllScreenEffects` |  |  |
| `StopAllScriptedConversions` | `(yes/no = 0, yes/no = 0, yes/no = 0)` |  |
| `StopAnimPlayback` | `(entity, anything = 0, yes/no = 0)` |  |
| `StopAnimTask` | `(entity, hash, hash, number = 3)` |  |
| `StopBringingVehicleToHalt` | `(entity)` |  |
| `StopCamPointing` | `(whole or name = 0)` |  |
| `StopCamShaking` | `(whole or name = 0, yes/no = 0)` |  |
| `StopCinematicCamShaking` | `(yes/no = 0)` |  |
| `StopCodeGameplayHint` | `(yes/no = 0)` |  |
| `StopControlShake` | `(whole or name = 0)` |  |
| `StopCurrentPlayingAmbientSpeech` | `(entity, whole or name = 0)` |  |
| `StopCurrentPlayingSpeech` | `(entity, whole or name = 0)` |  |
| `StopEntityAnim` | `(entity, hash, hash, number)` |  |
| `StopEntityFire` | `(entity, yes/no = 0, yes/no = 0)` |  |
| `StopFireInRange` | `(x, y, z = 0, number = 0)` |  |
| `StopGameplayCamShaking` | `(yes/no = 0)` | `test.later(function() StopGameplayCamShaking(true) end)` |
| `StopParticleFxLooped` | `(whole or name = 0, anything = 0)` |  |
| `StopPedSpeaking` | `(entity, yes/no = 0)` |  |
| `StopPedWeaponFiringWhenDropped` | `(entity)` |  |
| `StopPlaybackRecordedVehicle` | `(entity)` |  |
| `StopPlayerSwitch` | `()` |  |
| `StopPlayerTeleport` | `()` |  |
| `StopRenderingScriptCamsUsingCatchUp` | `(yes/no = 0, number = 0, whole or name = 0, yes/no = 0)` |  |
| `StopScreenEffect` |  |  |
| `StopScriptGlobalShaking` | `(yes/no = 0)` |  |
| `StopScriptedConversation` | `(whole or name = 0, yes/no = 0, yes/no = 0) -> whole` |  |
| `SuppressAgitationEventsNextFrame` | `()` |  |
| `SuppressCrimeThisFrame` | `(player, hash = 0, whole or name = 0, whole or name = 0, whole or name = 0)` |  |
| `SuppressNeonsOnVehicle` | `(entity, yes/no = 0)` |  |
| `SuppressShockingEventsNextFrame` | `()` |  |
| `SwapReinsForPeds` | `(entity)` |  |
| `TaskAchieveHeading` | `(entity, heading = 0, whole or name = 0)` |  |
| `TaskAnimalAlerted` | `(entity, entity, whole or name = 0)` |  |
| `TaskAnimalUnalerted` | `(entity, whole or name = 0, whole or name = 0, yes/no = 0, yes/no = 0)` |  |
| `TaskArrestPed` | `(entity, entity)` |  |
| `TaskBark` | `(entity, entity, yes/no = 0)` |  |
| `TaskBoardVehicle` | `(entity, entity, whole or name = 0, whole or name = 0, number = 0, whole or name = 0)` |  |
| `TaskBoatMission` | `(entity, entity, entity = 0, entity = 0, x, y, z = 0, whole or name = 0, number = 0, hash = 0, number = 0, whole or name = 0)` |  |
| `TaskCarriable` | `(entity, hash = 0, entity, hash = 0, whole or name = 0)` |  |
| `TaskClearDefensiveArea` | `(entity)` |  |
| `TaskClearListMenuItems` | `()` |  |
| `TaskClearLookAt` | `(entity)` |  |
| `TaskClimb` | `(entity, anything = 0)` |  |
| `TaskClimbLadder` | `(entity, number = 0, yes/no = 0, yes/no = 0, number = 0, yes/no = 0, x, y, z = 0)` |  |
| `TaskCombatAnimalChargePed` | `(entity, entity, anything = 0, anything = 0)` |  |
| `TaskCombatAnimalWarn` | `(entity, entity, whole or name = 0)` |  |
| `TaskCombatHatedTargets` | `(entity, x, y, z = 0, number = 0, whole or name = 0, whole or name = 0, whole or name = 0, whole or name = 0, number = 0)` |  |
| `TaskCombatHatedTargetsNoLosTest` | `(entity, anything = 0)` |  |
| `TaskCombatPed` | `(entity, entity, hash = 0, whole or name = 0, whole or name = 0, whole or name = 0)` |  |
| `TaskCombatPedAtCoords` | `(entity, entity, number = 0, number = 0, number = 0)` |  |
| `TaskCower` | `(entity, whole or name = 0, entity = 0, whole or name = 0)` |  |
| `TaskDisembarkVehicle` | `(entity, entity, whole or name = 0, whole or name = 0, number = 0, whole or name = 0)` |  |
| `TaskDriveBy` | `(entity, entity = 0, entity = 0, x, y, z = 0, number = 0, whole or name = 0, yes/no = 0, hash = 0)` |  |
| `TaskDuck` | `(entity, whole or name = 0)` |  |
| `TaskEnterVehicle` | `(entity, entity, whole = -1, whole = -1, number = 2, whole = 1)` | `turns(test, 10000, function() TaskEnterVehicle(who, it, -1, -1, 1.0, 1) end, function() TaskLeaveVehicle(who, it, 0) end)` |
| `TaskEvasiveAnim` | `(entity, entity, whole or name = 0)` |  |
| `TaskEveryoneLeaveVehicle` | `(entity, yes/no = 0)` |  |
| `TaskFleeCoord` | `(entity, x, y, z, whole = 0)` |  |
| `TaskFleePed` | `(entity, entity, whole = 0)` |  |
| `TaskFlyAway` | `(entity, entity)` |  |
| `TaskFlyToCoord` | `(entity, number = 0, x, y, z = 0, yes/no = 0, yes/no = 0)` |  |
| `TaskFlyingCircle` | `(entity, number = 0, x, y, z = 0, number = 0, number = 0)` |  |
| `TaskFollowToOffsetOfEntity` | `(entity, entity, x, y, z = 0, number = 0, whole or name = 0, number = 0, anything = 0, anything = 0, yes/no = 0, anything = 0, yes/no = 0)` |  |
| `TaskForceFireAtEntityWhileAiming` | `(entity, entity, whole or name = 0, whole or name = 0, yes/no = 0)` |  |
| `TaskForceMotionState` | `(entity, hash = 0, yes/no = 0)` |  |
| `TaskGoStraightToCoordRelativeToEntity` | `(entity, entity, x, y, z = 0, number = 0, whole or name = 0, whole or name = 0)` |  |
| `TaskGoToCoordAndAimAtHatedEntitiesNearCoord` | `(entity, x, y, z = 0, x, y, z = 0, number = 0, number = 0, whole or name = 0, whole or name = 0, hash = 0)` |  |
| `TaskGoToCoordAnyMeans` | `(entity, x, y, z = 0, number = 0, entity = 0, anything = 0, hash = 0, number = 0)` |  |
| `TaskGoToCoordAnyMeansExtraParams` | `(entity, x, y, z = 0, number = 0, entity = 0, anything = 0, hash = 0, number = 0, number = 0, number = 0, whole or name = 0, number = 0)` |  |
| `TaskGoToCoordWhileAimingAtCoord` | `(entity, x, y, z = 0, x, y, z = 0, number = 0, number = 0, whole or name = 0, whole or name = 0, hash = 0, entity = 0)` |  |
| `TaskGoToEntity` | `(entity, entity, whole = -1, number = 1, number = 1)` |  |
| `TaskGuardAssignedDefensiveArea` | `(entity, x, y, z = 0, number = 0, number = 0, whole or name = 0)` |  |
| `TaskGuardCurrentPosition` | `(entity, number = 0, number = 0, yes/no = 0)` |  |
| `TaskGuardDefensiveArea` | `(entity, whole or name = 0, entity, number = 0, number = 0, whole or name = 0)` |  |
| `TaskHandsUp` | `(entity, whole, entity = 0, whole = -1, whole = 0)` | `turns(test, 5000, function() TaskHandsUp(who, -1, me(), -1, false) end, function() ClearPedTasks(who) end)` |
| `TaskHeliChase` | `(entity, entity, x, y, z = 0)` |  |
| `TaskHeliMission` | `(entity, entity, entity = 0, entity = 0, x, y, z = 0, whole or name = 0, number = 0, number = 0, heading = 0, whole or name = 0, number = 0, whole or name = 0, x, y, z = 0, x, y, z = 0)` |  |
| `TaskIntimidated2` | `(entity, entity, whole or name = 0, yes/no = 0, yes/no = 0, yes/no = 0, yes/no = 0, yes/no = 0) -> yes/no` |  |
| `TaskInvestigate` | `(entity, x, y, z = 0, anything = 0, whole or name = 0)` |  |
| `TaskJump` | `(entity, anything = 0)` | `turns(test, 4000, function() TaskJump(who, true) end)` |
| `TaskJump2` | `(entity, x, y, z = 0, entity = 0)` |  |
| `TaskKnockedOut` | `(entity, whole or name = 0, yes/no = 0)` |  |
| `TaskKnockedOutSetDuration` | `(entity, whole or name = 0)` |  |
| `TaskKnockedOutSetTuning` | `(entity, number = 0)` |  |
| `TaskLeaveAnyVehicle` | `(entity, whole or name = 0, whole or name = 0)` |  |
| `TaskLeaveVehicle` |  | `turns(test, 10000, function() TaskEnterVehicle(who, it, -1, -1, 1.0, 1) end, function() TaskLeaveVehicle(who, it, 0) end)` |
| `TaskOpenVehicleDoor` | `(entity, entity, whole or name = 0, whole or name = 0, number = 0)` |  |
| `TaskParachute` | `(entity, anything = 0, anything = 0)` |  |
| `TaskPause` | `(entity, whole or name = 0)` |  |
| `TaskPerformSequence` | `(entity, whole or name = 0)` |  |
| `TaskPerformSequence2` | `(entity, whole or name = 0, number = 0, number = 0)` |  |
| `TaskPerformSequenceFromProgress` | `(entity, whole or name = 0, whole or name = 0, whole or name = 0)` |  |
| `TaskPersistentCharacter` | `(entity)` |  |
| `TaskPlaceCarriedEntityOnMount` | `(entity, entity, whole or name = 0, number = 0)` |  |
| `TaskPlaneMission` | `(entity, entity, entity = 0, entity = 0, x, y, z = 0, whole or name = 0, number = 0, number = 0, number = 0, whole or name = 0, x, y, z = 0, x, y, z = 0)` |  |
| `TaskPlaneTaxi` | `(entity, entity, x, y, z = 0, x, y, z = 0, number = 0)` |  |
| `TaskPlantBomb` | `(entity, x, y, z = 0, whole or name = 0)` |  |
| `TaskPlayAnim` |  |  |
| `TaskPlayAnimAdvanced` |  |  |
| `TaskPolice` | `(entity, anything = 0) -> yes/no` |  |
| `TaskPutPedDirectlyIntoCover` | `(entity, x, y, z = 0, whole or name = 0, yes/no = 0, anything = 0, anything = 0, anything = 0, whole or name = 0, anything = 0, yes/no = 0, anything = 0)` |  |
| `TaskPutPedDirectlyIntoCoverFromCoords` | `(entity, entity = 0, entity = 0, x, y, z = 0, x, y, z = 0, whole or name = 0, yes/no = 0, anything = 0, anything = 0, anything = 0, whole or name = 0, anything = 0, yes/no = 0, anything = 0)` |  |
| `TaskRappelFromHeli` | `(entity, number)` |  |
| `TaskReact` | `(entity, entity, x, y, z = 0, hash = 0, number = 0, number = 0, whole or name = 0)` |  |
| `TaskReloadWeapon` | `(entity, anything = 0)` |  |
| `TaskSetBlockingOfNonTemporaryEvents` | `(entity, yes/no = 0)` |  |
| `TaskSetCrouchMovement` | `(entity, whole or name = 0, yes/no = 0)` |  |
| `TaskSetSphereDefensiveArea` | `(entity, x, y, z = 0, number = 0)` |  |
| `TaskSharkCircleCoord` | `(entity, x, y, z = 0, number = 0, number = 0)` |  |
| `TaskShockingEventReact` | `(entity, whole or name = 0, anything = 0)` |  |
| `TaskShuffleToNextVehicleSeat` | `(entity, entity)` |  |
| `TaskSkyDive` | `(entity, anything = 0)` |  |
| `TaskSmartFleeCoord` |  |  |
| `TaskSmartFleePed` |  |  |
| `TaskStandStill` | `(entity, whole)` |  |
| `TaskStartScenarioAtPosition` | `(entity, hash = 0, x, y, z = 0, heading = 0, whole or name = 0, yes/no = 0, yes/no = 0, whole or name = 0, number = 0, yes/no = 0)` |  |
| `TaskStartScenarioInPlace` |  |  |
| `TaskStartScenarioInPlaceHash` | `(entity, hash = 0, whole or name = 0, yes/no = 0, hash = 0, number = 0, yes/no = 0)` |  |
| `TaskStayInCover` | `(entity)` |  |
| `TaskTurnPedToFaceCoord` | `(entity, x, y, z, whole = 0)` |  |
| `TaskTurnPedToFaceEntity` | `(entity, entity, whole or name = 0, anything = 0, number = 0, anything = 0)` | `if test.wait(2500) then TaskTurnPedToFaceEntity(who, me(), -1) end` |
| `TaskTurnToFaceClosestPed` | `(entity, number = 0, number = 0, whole or name = 0)` |  |
| `TaskUseNearestScenarioChainToCoord` | `(entity, entity, number = 0, whole or name = 0, yes/no = 0, yes/no = 0, yes/no = 0)` |  |
| `TaskUseNearestScenarioToCoord` | `(entity, x, y, z = 0, number = 0, whole or name = 0, yes/no = 0, yes/no = 0, yes/no = 0, yes/no = 0)` |  |
| `TaskUseNearestScenarioToCoordWarp` | `(entity, x, y, z = 0, number = 0, whole or name = 0, yes/no = 0, yes/no = 0, yes/no = 0, yes/no = 0)` |  |
| `TaskUseScenarioPoint` | `(entity, scenario point, hash = 0, whole = -1, yes/no = 1, yes/no = 0, hash = 0, yes/no = 0, number = -1, yes/no = 0, yes/no = 0)` |  |
| `TaskVehicleAddNextDestination` | `(entity, x, y, z = 0)` |  |
| `TaskVehicleAimAtCoord` | `(entity, x, y, z = 0)` |  |
| `TaskVehicleAimAtPed` | `(entity, entity)` |  |
| `TaskVehicleChase` | `(entity, entity, whole or name = 0)` |  |
| `TaskVehicleDriveStraightToPoint` | `(entity, entity, x, y, z = 0, number = 0, number = 0, hash = 0, yes/no = 0)` |  |
| `TaskVehicleDriveToCoord` | `(entity, entity, x, y, z = 0, number = 0, whole or name = 0, anything = 0, whole or name = 0, number = 0, number = 0)` |  |
| `TaskVehicleDriveToCoord2` | `(entity, x, y, z = 0, number = 0, whole or name = 0, whole or name = 0, number = 0, number = 0)` |  |
| `TaskVehicleDriveToDestination` | `(entity, entity, x, y, z = 0, number = 0, hash = 0, whole or name = 0, number = 0, number = 0, yes/no = 0, yes/no = 0)` |  |
| `TaskVehicleDriveToDestination2` | `(entity, x, y, z = 0, number = 0, hash = 0, whole or name = 0, number = 0, number = 0)` |  |
| `TaskVehicleDriveToPoint2` | `(entity, x, y, z = 0, number = 0, number = 0, hash = 0)` |  |
| `TaskVehicleDriveWander` | `(entity, entity, number = 0, hash = 0, yes/no = 0)` |  |
| `TaskVehicleEscort` | `(entity, entity, entity, whole or name = 0, number = 0, hash = 0, number = 0)` |  |
| `TaskVehicleFollow` | `(entity, entity, entity, number = 0, hash = 0, whole or name = 0, yes/no = 0)` |  |
| `TaskVehicleGotoNavmesh` | `(entity, entity, x, y, z = 0, number = 0, hash = 0, number = 0)` |  |
| `TaskVehicleMission` | `(entity, entity, entity, whole or name = 0, number = 0, hash = 0, number = 0, number = 0, yes/no = 0)` |  |
| `TaskVehicleMissionCoorsTarget` | `(entity, entity, x, y, z = 0, whole or name = 0, number = 0, hash = 0, number = 0, number = 0, yes/no = 0)` |  |
| `TaskVehicleMissionPedTarget` | `(entity, entity, entity, whole or name = 0, number = 0, hash = 0, number = 0, number = 0, yes/no = 0)` |  |
| `TaskVehiclePark` | `(entity, entity, x, y, z = 0, number = 0, whole or name = 0, number = 0, yes/no = 0)` |  |
| `TaskVehicleShootAtCoord` | `(entity, x, y, z = 0, number = 0)` |  |
| `TaskVehicleShootAtPed` | `(entity, entity, number = 0)` |  |
| `TaskVehicleTempAction` | `(entity, entity, whole, whole)` |  |
| `TaskWalkAway` | `(entity, entity)` |  |
| `TaskWanderAndConverseWithPed` | `(entity, entity, anything = 0, anything = 0)` |  |
| `TaskWanderInArea` | `(entity, x, y, z = 0, number = 0, number = 0, number = 0, yes/no = 0)` |  |
| `TaskWanderInVolume` | `(entity, whole or name = 0, number = 0, number = 0, yes/no = 0)` |  |
| `TaskWanderStandard` | `(entity, number = 10, whole = 10)` | `TaskWanderStandard(who, 10.0, 10)` |
| `TaskWanderSwim` | `(entity, number = 0)` |  |
| `TaskWarpPedIntoVehicle` | `(entity, entity, whole = -1)` |  |
| `TextBlockDelete` | `(whole or name = 0)` |  |
| `TextBlockIsLoaded` | `(whole or name = 0) -> yes/no` |  |
| `TextBlockIsStreamed` | `(whole or name = 0) -> yes/no` |  |
| `TextBlockRequest` | `(whole or name = 0) -> yes/no` |  |
| `ThefeedRemoveItem` |  |  |
| `TimeSincePedLastShot` | `(entity) -> number` |  |
| `TogglePlayerPedFlinch` | `(entity, x, y, z = 0, number = 0)` |  |
| `TrackVehicleVisibility` | `(entity)` |  |
| `TriggerEvent` |  |  |
| `TriggerEventInternal` |  |  |
| `TriggerLatentServerEvent` |  |  |
| `TriggerLatentServerEventInternal` |  |  |
| `TriggerMusicEventWithHash` | `(hash = 0) -> yes/no` |  |
| `TriggerServerCallback` |  |  |
| `TriggerServerCallbackAwait` |  |  |
| `TriggerServerEvent` |  |  |
| `TriggerServerEventInternal` |  |  |
| `TriggerSonarBlipOnEntity` | `(anything = 0, entity, anything = 0)` |  |
| `TriggerTrainWhistle` | `(entity, whole or name = 0, yes/no = 0, yes/no = 0)` |  |
| `Ui3dsceneClearPatchedData` | `()` |  |
| `UiPromptClearHorizontalOrientation` | `(whole or name = 0)` |  |
| `UiPromptContextSetPoint` | `(whole or name = 0, x, y, z = 0)` |  |
| `UiPromptContextSetRadius` | `(whole or name = 0, number = 0)` |  |
| `UiPromptContextSetVolume` | `(whole or name = 0, entity)` |  |
| `UiPromptDelete` | `(whole or name = 0)` |  |
| `UiPromptHasHoldModeCompleted` | `(whole or name = 0) -> yes/no` |  |
| `UiPromptIsEnabled` | `(whole or name = 0) -> yes/no` |  |
| `UiPromptIsJustPressed` | `(whole or name = 0) -> yes/no` |  |
| `UiPromptIsPressed` | `(whole or name = 0) -> yes/no` |  |
| `UiPromptIsValid` | `(whole or name = 0) -> yes/no` |  |
| `UiPromptRegisterBegin` | `() -> whole` |  |
| `UiPromptRegisterEnd` | `(whole or name = 0)` |  |
| `UiPromptSetAllowedAction` | `(whole or name = 0, hash = 0)` |  |
| `UiPromptSetAttribute` | `(whole or name = 0, whole or name = 0, yes/no = 0)` |  |
| `UiPromptSetControlAction` | `(whole or name = 0, hash = 0) -> whole` |  |
| `UiPromptSetEnabled` | `(whole or name = 0, yes/no = 0)` |  |
| `UiPromptSetHoldAutoFillMode` | `(whole or name = 0, whole or name = 0, whole or name = 0)` |  |
| `UiPromptSetHoldIndefinitelyMode` | `(whole or name = 0)` |  |
| `UiPromptSetHoldMode` | `(whole or name = 0, whole or name = 0)` |  |
| `UiPromptSetManualResolved` | `(whole or name = 0, yes/no = 0)` |  |
| `UiPromptSetMashAutoFillMode` | `(whole or name = 0, whole or name = 0, whole or name = 0)` |  |
| `UiPromptSetMashIndefinitelyMode` | `(whole or name = 0)` |  |
| `UiPromptSetMashManualMode` | `(whole or name = 0, number = 0, number = 0, number = 0, number = 0)` |  |
| `UiPromptSetMashManualModeDecaySpeed` | `(whole or name = 0, number = 0)` |  |
| `UiPromptSetMashManualModeIncreasePerPress` | `(whole or name = 0, number = 0)` |  |
| `UiPromptSetMashManualModePressedGrowthSpeed` | `(whole or name = 0, number = 0)` |  |
| `UiPromptSetMashMode` | `(whole or name = 0, whole or name = 0)` |  |
| `UiPromptSetMashWithResistanceMode` | `(whole or name = 0, whole or name = 0, number = 0, number = 0)` |  |
| `UiPromptSetPressedTimedMode` | `(whole or name = 0, whole or name = 0)` |  |
| `UiPromptSetPriority` | `(whole or name = 0, whole or name = 0)` |  |
| `UiPromptSetRegisterHorizontalOrientation` | `() -> hash` |  |
| `UiPromptSetRotateMode` | `(whole or name = 0, number = 0, whole or name = 0)` |  |
| `UiPromptSetStandardMode` | `(whole or name = 0, whole or name = 0)` |  |
| `UiPromptSetStandardizedHoldMode` | `(whole or name = 0, whole or name = 0)` |  |
| `UiPromptSetText` | `(whole or name = 0, hash = 0)` |  |
| `UiPromptSetTransportMode` | `(whole or name = 0, whole or name = 0)` |  |
| `UiPromptSetType` | `(whole or name = 0, whole or name = 0)` |  |
| `UiPromptSetUrgentPulsingEnabled` | `(whole or name = 0, yes/no = 0)` |  |
| `UiPromptSetVisible` | `(whole or name = 0, yes/no = 0)` |  |
| `UilogClearCachedObjective` | `()` |  |
| `UilogHasDisplayedCachedObjective` | `() -> yes/no` |  |
| `UilogPrintCachedObjective` | `(whole or name = 0)` |  |
| `UncuffPed` | `(entity)` |  |
| `UnfreezeRadioStation` | `(whole or name = 0)` |  |
| `UnloadCameraDataDict` | `(whole or name = 0)` |  |
| `UnlockIsLootable` | `(whole or name = 0, hash = 0) -> yes/no` |  |
| `UnlockIsNew` | `(whole or name = 0, hash = 0) -> yes/no` |  |
| `UnlockIsUnlockFlagSet` | `(whole or name = 0, whole or name = 0) -> yes/no` |  |
| `UnlockIsUnlocked` | `(hash = 0, whole or name = 0) -> yes/no` |  |
| `UnlockIsVisible` | `(hash = 0, whole or name = 0) -> yes/no` |  |
| `UnlockMinimapAngle` | `()` |  |
| `UnlockRadioStationTrackList` | `(whole or name = 0, whole or name = 0)` |  |
| `UnpinInterior` | `(whole or name = 0)` |  |
| `UnpinMapEntity` | `(whole or name = 0)` |  |
| `UnregisterInteractionGroup` | `(whole or name = 0)` |  |
| `UnregisterRawNuiCallback` |  |  |
| `UnreserveAmbientPeds` | `(whole or name = 0)` |  |
| `UpdateNavmeshBlockingObject` | `(whole or name = 0, x, y, z = 0, x, y, z = 0, heading = 0, whole or name = 0)` |  |
| `UpdateOnscreenKeyboard` |  |  |
| `UpdatePedWoundEffect` | `(entity, number = 0)` |  |
| `UpdatePlayerTeleport` | `(player, anything = 0) -> yes/no` |  |
| `UpdateTaskHandsUpDuration` | `(entity, whole or name = 0)` |  |
| `UpdateTaskSweepAimPosition` | `(entity, x, y, z = 0)` |  |
| `UseFootstepScriptSweeteners` | `(entity, whole or name = 0, hash = 0)` |  |
| `UseParticleFxAsset` | `(whole or name = 0)` |  |
| `UseWaypointRecordingAsAssistedMovementRoute` | `(whole or name = 0, yes/no = 0, number = 0, number = 0, yes/no = 0, yes/no = 0, yes/no = 0)` |  |
| `Vdist` |  |  |
| `Vdist2` |  |  |
| `VehToNet` |  |  |
| `VehicleWaypointPlaybackGetIsPaused` | `(entity) -> yes/no` |  |
| `VehicleWaypointPlaybackOverrideSpeed` | `(entity, number = 0)` |  |
| `VehicleWaypointPlaybackPause` | `(entity)` |  |
| `VehicleWaypointPlaybackResume` | `(entity)` |  |
| `VehicleWaypointPlaybackUseDefaultSpeed` | `(entity)` |  |
| `ViChargeSpecialAbility` | `(player, whole or name = 0, number = 0, yes/no = 0, yes/no = 0)` |  |
| `ViFillPlayerSpecialAbilityPart` | `(player, whole or name = 0, whole or name = 0)` |  |
| `ViGetAreaCoords` | `(whole or name = 0) -> vector3` |  |
| `ViGetClockEpochSeconds` | `() -> whole` |  |
| `ViGetPedVital` | `(entity, whole) -> number` |  |
| `ViGetPedVitalMax` | `(entity, whole or name = 0) -> number` |  |
| `ViGetPerscharCharacterHash` | `(entity) -> whole` |  |
| `ViGetPersistentCharacter` | `(hash = 0) -> entity` |  |
| `ViGetPlayerCharacterHash` | `(player) -> whole` |  |
| `ViGetPlayerSpecialAbilityAmount` | `(player, whole or name = 0) -> number` |  |
| `ViGetSecondaryPlayerPed` | `() -> entity` |  |
| `ViIsPedUsable` | `(entity, whole or name = 0) -> yes/no` |  |
| `ViIsPointInArea` | `(whole or name = 0, x, y, z = 0) -> yes/no` |  |
| `ViRaisePlayerWantedLevel` | `(player, whole or name = 0)` |  |
| `ViResetPlayerSpecialAbility` | `(player, whole or name = 0)` |  |
| `ViSetPedVital` | `(entity, number, whole)` |  |
| `VimpIsLoadingScreenShown` |  |  |
| `Wait` |  |  |
| `WarpPedOutOfVehicle` | `(entity)` |  |
| `WasEventCanceled` |  |  |
| `WasPedKilledByStealth` | `(entity) -> yes/no` |  |
| `WasPedKilledByTakedown` | `(entity) -> yes/no` |  |
| `WasPedKnockedOut` | `(entity) -> yes/no` |  |
| `WasPedSkeletonUpdated` | `(entity) -> yes/no` |  |
| `WashDecalsFromVehicle` | `(entity, number = 0)` |  |
| `WashDecalsInRange` | `(x, y, z = 0, number = 0, number = 0)` |  |
| `WaterOverrideSetStrength` | `(number = 0)` |  |
| `WaypointPlaybackGetIsAiming` | `(entity) -> yes/no` |  |
| `WaypointPlaybackGetIsPaused` | `(entity) -> yes/no` |  |
| `WaypointPlaybackOverrideSpeed` | `(entity, number = 0, yes/no = 0, number = 0, yes/no = 0)` |  |
| `WaypointPlaybackPause` | `(entity, yes/no = 0, yes/no = 0, yes/no = 0)` |  |
| `WaypointPlaybackResume` | `(entity, yes/no = 0, whole or name = 0, whole or name = 0)` |  |
| `WaypointPlaybackStartAimingAtPed` | `(entity, entity, yes/no = 0, number = 0)` |  |
| `WaypointPlaybackStartShootingAtCoord` | `(entity, x, y, z = 0, yes/no = 0, hash = 0, number = 0)` |  |
| `WaypointPlaybackStartShootingAtEntity` | `(entity, entity, yes/no = 0, hash = 0, number = 0)` |  |
| `WaypointPlaybackStartShootingAtPed` | `(entity, entity, yes/no = 0, hash = 0, number = 0)` |  |
| `WaypointPlaybackStopAimingOrShooting` | `(entity)` |  |
| `WaypointPlaybackUseDefaultSpeed` | `(entity)` |  |
| `WaypointRecordingGetSpeedAtPoint` | `(whole or name = 0, whole or name = 0) -> number` |  |
| `World3dToScreen2d` | `(x, y, z) -> yes/no, number, number` | `local seen, x, y = World3dToScreen2d(at.x, at.y, at.z)` |
