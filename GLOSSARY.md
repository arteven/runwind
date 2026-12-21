# Runwind

Runwind is a personal tool for reviewing World of Warcraft Mythic+ runs, healer-focused: video of a run played in step with what the combat log says happened.

## Language

### The run

**Run**:
One Mythic+ keystone attempt, as identified by Raider.IO or, for one the **Recorder** kept, by the id Runwind gave it.
_Avoid_: Key, dungeon, attempt

**Origin**:
Where a **Run** came from: a Raider.IO link, or recorded by Runwind. A **Run** of one **Origin** is never the same **Run** as one of another, even for the same key.

**Outcome**:
How a **Run** ended: **Timed**, **Over time** (completed past the timer), **Abandoned** (you left the dungeon and did not come back) or **Unknown** (the recording stopped without the game saying: the log went silent, the game closed, or the file was recovered after a crash). A **Run** you recorded has no upgrade count.
_Avoid_: Result, status, depleted

**Library**:
The **Runs** you've opened or recorded, kept on this machine.
_Avoid_: History, collection, saved runs

**Pull**:
One combat segment within a **Run**, either a boss or trash. A recorded Run's log doesn't mark trash, so its trash Pulls are cut by "new unit or half dead": a unit first touched long after the last new one, or once half the Pull's units have died, starts the next, and the Pull is named after the unit that took the most party damage.
_Avoid_: Fight, encounter, pack

**Enemy ability**:
An ability cast by an enemy during a **Pull**, placed on the timeline so you can see what was cast when.
_Avoid_: Boss spell, mechanic

**Dangerous ability**:
An **Enemy ability** worth watching: one that boss-mod addons or the game itself flag as dangerous, or one that caused a death or **Near-death** in the **Run**. On trash, only these show by default.
_Avoid_: Key ability, important ability, mechanic

**Hidden spell**:
A spell, the party's or an enemy's, you chose never to see on the timeline, in any **Run**. It is told apart by its name and by whose it is. A death it caused still shows.
_Avoid_: Ignored spell, filtered spell, blacklist

**Near-death**:
A moment in a **Run** when a player's health fell to a sliver (10% by default) and they didn't die. It marks a death that almost happened.
_Avoid_: Close call, low health

**Spike**:
A short stretch of a **Run** when the whole party takes heavy damage at once: a 5 s window of the party's damage that reaches the 95th percentile of that Run's own windows, so every Run has Spikes at its hardest moments. Spikes that overlap or nearly touch count as one.
_Avoid_: Burst, damage window, big pull

**Lust window**:
The stretch of a **Run** while the party's Bloodlust (or Heroism, Time Warp and the like) is active. It belongs to the party, not to whoever cast it.
_Avoid_: Bloodlust, hero, BL

**Tracked player**:
A player of the **Run** whose lane is expanded into their role's rows. The healer is one unless you say otherwise; what you choose belongs to that **Run**. Every party member has a lane, tracked or not.
_Avoid_: Selected player, focus

**Cooldown**:
A press of a defensive, external, healing or raid ability that takes at least the **Cooldown threshold** to come back.
_Avoid_: CD (on screen it may be short for it), major ability

**Cooldown threshold**:
How long an ability must take to come back for its presses to be **Cooldowns** (30 s by default). One for every player and category.

**External**:
A defensive **Cooldown** cast on someone else.

**Raid cooldown**:
A defensive **Cooldown** that covers the whole party.

**Received cooldown**:
Someone else's **External** or **Raid cooldown** as it reached a player: once per press. On the caster's side the press is the cooldown _given_.

### Sources

**Recorder**:
The part of Runwind that records keys automatically.

**Recording**:
What the **Recorder** makes of one key: its video file and the part of your own game's combat log written during the key. Once it is finished it becomes a **Run** of **Origin** recorded, with that video as its **Footage** and that part of the log as its **Log**.
_Avoid_: Capture, clip

**Footage**:
A video recording of a **Run**. One **Run** can have several, for example different players' points of view.
_Avoid_: VOD, stream, clip

**Footage locator**:
Where a piece of **Footage** lives: the platform and the platform's id of the video, never a stream address; for a recording the **Recorder** made, the name of its file in the recordings folder. It is the Footage's identity, so two pieces of Footage are the same video when their locators are equal. `run.json` keeps it under `locator`.

**Recording**:
**Footage** that Runwind itself captured of a **Run**. A **Recording** is **Temporary** until you save it. Only recordings are ever deleted by Runwind: when the space they may use runs out, the oldest **Temporary** one goes, and its **Run** goes with it.
_Avoid_: Capture, clip

**Your characters**:
The characters you play: the ones your own game flagged as yours in the **Runs** the **Recorder** recorded, and the ones you add by hand in Settings. A **Run** of yours carries the person icon in the **Library**: every recorded **Run**, and any other **Run** whose roster holds one of them.
_Avoid_: My characters, alts, roster

**Temporary**:
A recorded **Run** you haven't saved. When space runs out, the oldest **Temporary** **Run** is deleted with its **Recording**, without notice. Every **Recording** starts **Temporary**.

**Saved**:
A recorded **Run** kept for good: never deleted to make room, and outside the space limit for **Temporary** recordings. The video stays where it is. Only you delete a **Saved** **Run**.
_Avoid_: Lock, pin, favourite, archive

**Availability check**:
Asking whether a piece of **Footage** can still be played, without playing it. It runs in the background each time the **Run** opens, and only an answer about the video itself (it is there, or it is gone) is kept.
_Avoid_: Validation, health check

**Log**:
What a **Run**'s events are read from: the Warcraft Logs report data that covers it or, for a recorded **Run**, the part of your own game's combat log written during its key.
_Avoid_: Report, parse, and "combat log" for anything but that own file

**Runwind addon**:
The small in-game addon Runwind installs into World of Warcraft so the game writes the combat log, with advanced detail, for every key. It is the only part of Runwind that runs inside the game.
_Avoid_: Logger, SimpleCombatLogger, plugin

**Log locator**:
Where a **Log** lives: for Warcraft Logs, the report code and the fight in it (the one place the host's own words, _report_ and _fight_, are kept: see `docs/adr/0002-log-locator-names-the-warcraft-logs-fight.md`). A **Run** keeps the locator of the fight that matched it, which may not be the fight the pasted link named. A recorded **Run**'s locator names the slice of your own combat log kept with it, which is never downloaded.

**Log status line**:
The line under a **Run**'s row while its **Log** downloads (a ring and how far it is) or when it failed to attach (red, with the reason). The **Replay** of a **Run** without a **Log** shows the same line under its attach field. It vanishes when the **Log** is in.

### Watching

**Sync**:
The mapping between **Footage** time and **Log** time for one piece of **Footage**, fixed by an **Anchor**. Either estimated (from what a **Run**'s origin says, good to about a second), read from the clocks of a recording (good to about a fifth of a second), or set by the user.
_Avoid_: Offset, alignment

**Anchor**:
One moment matched between **Footage** and **Log**: a point in the video paired with a point in the **Log**. Usually **Key start**, but any moment visible in both will do.
_Avoid_: Marker, sync point

**Key start**:
The moment the start countdown reaches zero. The **Replay** timeline counts from it, and the default **Anchor** sits one second before it, where the countdown first shows "1". It is neither when the **Log**'s clock starts nor when the official timer starts.
_Avoid_: Dungeon start, key activation, barrier drop, pull timer

**Replay**:
Playing a **Run** back along its **Log**, with **Footage** held in **Sync** when the **Run** has any. Not Raider.IO's "Mythic+ Replays" (an in-game race against a past run) nor Warcraft Logs' map replay (positions on a dungeon map).
_Avoid_: Playback, review session

**Playhead**:
Where the **Replay** is in the **Run**: the teal line on the timeline and the clock in the play bar. Without **Footage** it runs on its own clock; with Footage it follows the video.
_Avoid_: Cursor, position marker
