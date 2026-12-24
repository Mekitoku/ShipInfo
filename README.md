# Ship Info

Client plugin for Space Engineers 1, loaded by [Pulsar](https://github.com/SpaceGT/Pulsar).

It makes the grid information on the **Info** tab of the terminal cover exactly the current ship: the grid and its subgrids on rotors, hinges and pistons, but nothing docked by a connector or landing gear.

| | Game | With this plugin |
|---|---|---|
| Total and dry mass | all connected ships are included, also through a station | this ship only |
| Blocks, PCU, thrusters, triangles, ... | main grid only, without subgrids | this ship with subgrids |
| Physical shapes | main grid only | unchanged, the limit applies to each grid |

- The tooltip of the two mass rows still shows the mass with all connected ships. Stations are not part of it, because the game has no mass for them.
- The values are refreshed once per second while the terminal is open.
- The game shows a mass of 0 for stations. This is unchanged, the tooltip explains it.
- Client side only, nothing is changed on the blocks or the server.

## How it works

No Harmony patches. The plugin reads two private fields of the info tab by reflection and replaces the text of the rows. If the list has an unknown layout after a game update, it is left unchanged. The reason is written to the game log, marked with `[ShipInfo]`.

## Build

```
dotnet build ClientPlugin -c Release
```

The game folder is detected from Steam. To override it, add `-p:Bin64="<path>\Bin64"`.
Copy `ClientPlugin\bin\Release\net472\ShipInfo.dll` to `<Pulsar>\Legacy\Local\`.

## License

[MIT](LICENSE)
