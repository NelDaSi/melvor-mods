# Game API notes (namespace GamesByMalcs.Melvor2)

- `Components.Actions.ActiveActionManager`: ActionStarted/ActionStopped, ActiveActions, HasActiveAction, TryStopActive(bool), WriteTo/ReadFrom.
- `Components.Actions.ActionComponent`: TryStart, CanStart, TryStop(bool), QueueOrTryStop, SelectCurrentAction; events Started/Stopped/Ticked/ItemAdded.
- `Components.ActionUntilX.ActionUntilXComponent`: SetStopFromOption, SetStopCondition, SetStopGoal, ClearExistingStop.
- `IStopOption`: CreateCondition/CreateGoal; impls LevelStopOption, ItemCurrencyQuantityStopOption.
- `Components.Actions.Conditions`: ItemOwned, CurrencyOwned, IsActive, MaxItemOwned, MaxCurrencyOwned; `Condition.CheckIfMet()`.
