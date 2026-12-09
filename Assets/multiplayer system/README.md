# Multiplayer

Matter opens private rooms: create a room, invite friends or share the code, choose a mode, add bots if needed, and start together. Online Match searches the selected mode and waits 15 seconds before filling empty slots with bots. Friends must actively enter matchmaking to join. Rooms lock when a match starts; the host leaving ends the match.

## Skate mode

Left mouse: slide. Middle mouse: throw a bomb or place mines. Items and slide are available to humans and bots; the host checks attack range, walls, cooldowns, damage, knockdowns, inventory, and scores. Kills and deaths update the owning human's profile; bots never write profile progress.

Esc opens pause in every mode. Online pause blocks your input while the match continues. Offline pause freezes the game. Resume restores the selected controller; Leave returns to the menu.

Other modes retain their movement preview and existing offline gameplay. Only skate has online combat and scoring. Player movement remains owner-controlled and matches run on a player host; this is not an anti-cheat or trusted ranked economy.

## Organization

- Rooms: session lifecycle and public search.
- Invites: friends invitations.
- Network: shared avatars, movement, appearance, bots, and scene connections.
- Modes: reusable mode definitions and rule interface.
- Skate: three scripts for combat state, match rules/HUD, and network items.
- UI: room menu and player rows.
- multiplayer prefabs / multiplayer modes: configured assets.

Add a mode by creating a MultiplayerMode asset and a NetworkModeRules prefab, adding its scene to Build Settings, then adding the definition to the Multiplayer Manager. Existing room and invitation code can be reused. Use the same updated build on every device (room protocol 16).

## Verification

Punching has been removed from player input, bot decisions, server attacks, controls, settings, and animation. The former attack action value 1 is rejected; slide and item action values remain unchanged. Room protocol 16 separates the updated network state from older builds.

Cloud discovery and a second account joining a room were checked previously. Combat between two separate game clients still needs a two-device test. Create a private skate room, join its code on the second device, ready/start, and confirm attacks, health, respawns, standings, and leaving on both screens.
