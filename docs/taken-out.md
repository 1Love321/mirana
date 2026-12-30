# Taken out for now

Integrations that left the app but may return. The commit is the last one that has the integration: compare against it to
bring the code back. `settings.json` keeps the player's values, unread, so they are there again when it returns.

| What | Issue | Last commit with it | Kept in settings.json |
|---|---|---|---|
| Lossless Scaling: frame generation and scaling | #465 | 3feed1a | `FrameGenByGame`, `LsProfileTitles`, `LsDelayLowered` |
| SteamGridDB: the artwork picker, missing covers, square artwork on Home | #466 | 7059e1c | `Artwork` (`AutoFill`, `HideFlagged`, `SquareTiles`). Picked covers stay in use; a key of the player's own is deleted |
| Epic Games and GOG | #467 | 7059e1c | The stores' settings; the games that left are listed in `taken-out-games.json`, with their favourites, collections and progress |
| IGDB details about single games | #468 | 7059e1c | Nothing. The service (`services/metadata`) stays for charts (#441) |
