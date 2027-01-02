## What a game has to change

- Nothing for existing games; the new overland travel HUD is opt-in. Games adopting it declare `<RustyEngineProductInputIntent Include="worlds.travel" Value="payload:worlds.travel.v1" />`.

## What looks, behaves or costs differently

- Nothing changes for existing screens or controls.

## What is new

- Added `RustyWorlds.Presentation.TravelPage` (`worlds.travel.v1`) and skinnable `src/ui/worlds-travel.ts` (`mountTravel`) with `--worlds-travel-*` base styles in `src/ui/worlds-theme.ts` for Mount & Blade-style overland travel over `RustyWorlds.Roads` (time speed bar, pace selector, route preview & ETA readout, terrain/weather factors, supply/stamina gauges, projected 3D route lines & settlement/party markers, landmarks list, spotted travellers rail, live encounter decision banner, and full keyboard/mouse/controller parity).
