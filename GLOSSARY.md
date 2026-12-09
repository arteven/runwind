# Runwind

Runwind is a personal tool for reviewing World of Warcraft Mythic+ runs, healer-focused: video of a run played in step with what the combat log says happened.

## Language

### The run

**Run**:
One Mythic+ keystone attempt, as identified by Raider.IO.
_Avoid_: Key, dungeon, attempt

**Pull**:
One combat segment within a **Run**, either a boss or trash.
_Avoid_: Fight, encounter, pack

**Enemy ability**:
An ability cast by an enemy during a **Pull**, placed on the timeline so you can see what was cast when.
_Avoid_: Boss spell, mechanic

**Tracked player**:
A player from the **Run** you chose to show as a lane on the timeline.
_Avoid_: Selected player, focus

### Sources

**Footage**:
A video recording of a **Run**. One **Run** can have several, for example different players' points of view.
_Avoid_: VOD, stream, clip

**Log**:
The Warcraft Logs report data that covers a **Run**.
_Avoid_: Report, combat log, parse

### Watching

**Sync**:
The mapping between **Footage** time and **Log** time for one piece of **Footage**.
_Avoid_: Offset, alignment

**Replay**:
Playing a **Run** back along its **Log**, with **Footage** held in **Sync** when the **Run** has any. Not Raider.IO's "Mythic+ Replays" (an in-game race against a past run) nor Warcraft Logs' map replay (positions on a dungeon map).
_Avoid_: Playback, review session
