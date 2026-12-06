# Game API notes (namespace GamesByMalcs.Melvor2)

- `Components.Actions.ActiveActionManager`: ActionStarted/ActionStopped, ActiveActions, HasActiveAction, TryStopActive(bool), WriteTo/ReadFrom.
- `Components.Actions.ActionComponent`: TryStart, CanStart, TryStop(bool), QueueOrTryStop, SelectCurrentAction; events Started/Stopped/Ticked/ItemAdded.
- `Components.ActionUntilX.ActionUntilXComponent`: SetStopFromOption, SetStopCondition, SetStopGoal, ClearExistingStop.
- `IStopOption`: CreateCondition/CreateGoal; impls LevelStopOption, ItemCurrencyQuantityStopOption.
- `Components.Actions.Conditions`: ItemOwned, CurrencyOwned, IsActive, MaxItemOwned, MaxCurrencyOwned; `Condition.CheckIfMet()`.

## Used by the Task Queue (verified live)
- Game: found via the `GameView` node's field of type `Game`. `Game.Entities.GetAllObjects()` gives the entities; `Game.Data.GetDataRegistryOutput<Item>()` / `TryGetObject<Item>(id, out item)` for items; bank count: `BankEntity.Inventory.GetQuantity(item)`.
- Gathering (`WoodcuttingEntity`, `MiningEntity`, `FishingEntity`): `Action.Trees|Rocks|Recipes`, `SelectTree|SelectRock|SelectRecipe` (+ `SetCurrentLocation` for fishing), then `Action.TryStart()` if not already started.
- Crafting (`CraftingActionComponent<TRecipe,TActive>`; Cooking, Firemaking, Herblore, and `ArtisanActionComponent` for Smithing/Crafting/Fletching/Runecrafting/Beastcrafting): `ActiveRecipes`, `SelectRecipe(active)`, `TryStart()`. `recipe.Products`, `recipe.Requirements.AreMet`, `ShowInMilestones`.
- Thieving: `ActiveLocations[recipe.Category]` → `SelectCategory`, `SelectRecipe`, then `TryStartActiveRecipe(active)` (plain `TryStart` refuses).
- Combat: `CombatEntity.Areas.ActiveAreas` (`Area` is a `CombatArea` with `Enemies`, or a `Dungeon`), `Areas.SelectEnemy(area, enemy)` / `SelectDungeon`, `Action.TryStart()`. Kills: `CombatEntity.Enemy.Killed` (`EventHandler<EnemyKilledEventArgs>`). Unsubscribe on mod shutdown.
- Stop everything: `Game.ActionManager.TryStopActive(true)`.
- Levels: `entity.Experience.Level`.
