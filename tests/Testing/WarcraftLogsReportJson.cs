using System.Text;
using System.Text.Json.Nodes;

namespace Runwind.Testing;

/// <summary>
/// Builds the bodies of Warcraft Logs' GraphQL answers for a report with chosen fights, for tests
/// and design-data states. Only the fields Runwind reads are written; the committed fixtures hold
/// the full real shape.
/// </summary>
public sealed record WarcraftLogsReportJson
{
    public string Code { get; init; } = "AbCdEfGh12345678";

    public IReadOnlyList<Fight> Fights { get; init; } = [];

    /// <summary>The report's actors that are players: (actor id, name). Their ids are what the events refer to.</summary>
    public IReadOnlyList<(int Id, string Name)> Players { get; init; } = [];

    /// <summary>The report's enemy actors that it marks as an encounter's boss: (actor id, name).</summary>
    public IReadOnlyList<(int Id, string Name)> Enemies { get; init; } = [];

    /// <summary>The report's enemy actors that are no boss: (actor id, name).</summary>
    public IReadOnlyList<(int Id, string Name)> Adds { get; init; } = [];

    /// <summary>The report's actors that are players' pets and guardians: (actor id, name).</summary>
    public IReadOnlyList<(int Id, string Name)> Pets { get; init; } = [];

    /// <summary>Which player each pet or guardian of <see cref="Pets"/> is of: pet id to player id. One not here names no owner.</summary>
    public IReadOnlyDictionary<int, int> PetOwners { get; init; } = new Dictionary<int, int>();

    /// <summary>The abilities the report names: (game id, name).</summary>
    public IReadOnlyList<(int Id, string Name)> Abilities { get; init; } = [];

    /// <summary>Damage players took, timed from the fight's start.</summary>
    public IReadOnlyList<DamageTaken> Damage { get; init; } = [];

    /// <summary>Deaths of players, timed from the fight's start.</summary>
    public IReadOnlyList<Death> Deaths { get; init; } = [];

    /// <summary>What enemies cast, timed from the fight's start.</summary>
    public IReadOnlyList<EnemyCasting> EnemyCasts { get; init; } = [];

    /// <summary>What players (or their pets) cast, timed from the fight's start.</summary>
    public IReadOnlyList<PlayerCasting> PlayerCasts { get; init; } = [];

    /// <summary>The dispels that landed, timed from the fight's start.</summary>
    public IReadOnlyList<Dispelling> Dispels { get; init; } = [];

    /// <summary>The debuffs put on players, timed from the fight's start.</summary>
    public IReadOnlyList<Debuffing> Debuffs { get; init; } = [];

    /// <summary>The buffs put on players, timed from the fight's start.</summary>
    public IReadOnlyList<Buffing> Buffs { get; init; } = [];

    public JsonObject FightsAnswer() => Report(new JsonObject
    {
        ["fights"] = new JsonArray([.. Fights.Select(fight => (JsonNode)fight.ToNode())]),
    });

    public JsonObject FightHeaderAnswer(int fightId) => Report(new JsonObject
    {
        ["code"] = Code,
        ["fights"] = new JsonArray([.. Fights.Where(fight => fight.Id == fightId).Select(fight =>
        {
            var node = fight.ToNode();
            node["dungeonPulls"] = new JsonArray([.. fight.Pulls.Select(pull => (JsonNode)pull.ToNode(fight.Start))]);
            return (JsonNode)node;
        })]),
    });

    /// <summary>The icon file the report names for an ability: each has its own, after its name.</summary>
    public static string IconOf(string ability) => ability.ToLowerInvariant().Replace(' ', '_').Replace("'", "", StringComparison.Ordinal) + ".jpg";

    public JsonObject AbilitiesAnswer() => Report(new JsonObject
    {
        ["masterData"] = new JsonObject
        {
            ["abilities"] = new JsonArray([
                new JsonObject { ["gameID"] = 1, ["name"] = "Melee", ["icon"] = "ability_meleedamage.jpg", ["type"] = "1" },
                .. Abilities.Select(ability => (JsonNode)new JsonObject { ["gameID"] = ability.Id, ["name"] = ability.Name, ["icon"] = IconOf(ability.Name), ["type"] = "1" }),
            ]),
            ["actors"] = new JsonArray([
                .. Players.Select(player => (JsonNode)new JsonObject { ["id"] = player.Id, ["name"] = player.Name, ["type"] = "Player", ["subType"] = "Priest" }),
                .. Enemies.Select(enemy => (JsonNode)new JsonObject { ["id"] = enemy.Id, ["name"] = enemy.Name, ["type"] = "NPC", ["subType"] = "Boss" }),
                .. Adds.Select(add => (JsonNode)new JsonObject { ["id"] = add.Id, ["name"] = add.Name, ["type"] = "NPC", ["subType"] = "NPC" }),
                .. Pets.Select(pet => (JsonNode)new JsonObject { ["id"] = pet.Id, ["name"] = pet.Name, ["type"] = "Pet", ["subType"] = "Pet", ["petOwner"] = PetOwners.TryGetValue(pet.Id, out var owner) ? owner : null }),
            ]),
        },
    });

    /// <summary>One page of an event stream's answer: <paramref name="events"/> are the events in it, already in the host's shape.</summary>
    public static JsonObject EventsAnswer(long? nextPage, IEnumerable<JsonNode>? events = null) => Report(new JsonObject
    {
        ["events"] = new JsonObject { ["data"] = new JsonArray([.. events ?? []]), ["nextPageTimestamp"] = nextPage },
    });

    /// <summary>The damage events of a fight (<c>damage</c>), with report-relative timestamps.</summary>
    public IEnumerable<JsonNode> DamageEvents(Fight fight) => Damage.Select(hit =>
    {
        var node = new JsonObject
        {
            ["timestamp"] = fight.Start + hit.AtMs,
            ["type"] = "damage",
            ["sourceID"] = hit.SourceId,
            ["targetID"] = hit.PlayerId,
            ["abilityGameID"] = hit.AbilityId,
            ["amount"] = hit.Amount,
        };
        if (hit.Absorbed > 0)
        {
            node["absorbed"] = hit.Absorbed;
        }

        if (hit.HitPoints is { } hitPoints)
        {
            node["resourceActor"] = hit.ResourceActor;
            node["hitPoints"] = hitPoints;
            node["maxHitPoints"] = hit.MaxHitPoints;
        }

        return (JsonNode)node;
    });

    /// <summary>The death events of a fight, with report-relative timestamps.</summary>
    public IEnumerable<JsonNode> DeathEvents(Fight fight) => Deaths.Select(death => (JsonNode)new JsonObject
    {
        ["timestamp"] = fight.Start + death.AtMs,
        ["type"] = "death",
        ["sourceID"] = death.SourceId,
        ["targetID"] = death.PlayerId,
        ["abilityGameID"] = 0,
        ["killerID"] = death.SourceId,
        ["killingAbilityGameID"] = death.AbilityId,
    });

    /// <summary>
    /// The enemy cast events of a fight, with report-relative timestamps: a <c>begincast</c> for a cast with a cast
    /// time, and a <c>cast</c> for one that finished. As the host does, a <c>begincast</c> names no target.
    /// </summary>
    public IEnumerable<JsonNode> EnemyCastEvents(Fight fight) => EnemyCasts
        .SelectMany(casting =>
        {
            var events = new List<(long At, JsonObject Event)>();
            if (casting.CastMs > 0)
            {
                events.Add((casting.AtMs, EnemyEvent(fight, casting, "begincast", casting.AtMs, -1)));
            }

            if (casting.InterruptedAfterMs is null && !casting.Unfinished)
            {
                events.Add((casting.AtMs + casting.CastMs, EnemyEvent(fight, casting, "cast", casting.AtMs + casting.CastMs, casting.TargetId)));
            }

            return events;
        })
        .OrderBy(item => item.At)
        .Select(item => (JsonNode)item.Event);

    /// <summary>
    /// The player cast events of a fight, with report-relative timestamps: a <c>begincast</c> for a cast with a cast
    /// time, and a <c>cast</c> that carries the caster's resources when given.
    /// </summary>
    public IEnumerable<JsonNode> PlayerCastEvents(Fight fight) => PlayerCasts
        .SelectMany(casting =>
        {
            var events = new List<(long At, JsonObject Event)>();
            JsonObject Event(string type, long at) => new()
            {
                ["timestamp"] = fight.Start + at,
                ["type"] = type,
                ["sourceID"] = casting.PlayerId,
                ["targetID"] = type == "cast" ? casting.TargetId : -1,
                ["abilityGameID"] = casting.AbilityId,
            };

            if (casting.CastMs > 0)
            {
                events.Add((casting.AtMs, Event("begincast", casting.AtMs)));
            }

            if (!casting.Unfinished)
            {
                var cast = Event("cast", casting.AtMs + casting.CastMs);
                if (casting.Mana is not null || casting.Resource != 0)
                {
                    cast["resourceActor"] = 1;
                    cast["classResources"] = new JsonArray(casting.Mana is { } mana
                        ? new JsonObject { ["type"] = 0, ["amount"] = (long)Math.Round(mana * 2500), ["max"] = 250_000 }
                        : new JsonObject { ["type"] = casting.Resource, ["amount"] = 40, ["max"] = 100 });
                }

                if (casting.Fake)
                {
                    cast["fake"] = true;
                }

                events.Add((casting.AtMs + casting.CastMs, cast));
            }

            return events;
        })
        .OrderBy(item => item.At)
        .Select(item => (JsonNode)item.Event);

    /// <summary>The dispel events of a fight, with report-relative timestamps.</summary>
    public IEnumerable<JsonNode> DispelEvents(Fight fight) => Dispels
        .OrderBy(dispel => dispel.AtMs)
        .Select(dispel => (JsonNode)new JsonObject
        {
            ["timestamp"] = fight.Start + dispel.AtMs,
            ["type"] = "dispel",
            ["sourceID"] = dispel.SourceId,
            ["targetID"] = dispel.TargetId,
            ["abilityGameID"] = dispel.AbilityId,
            ["extraAbilityGameID"] = dispel.RemovedId,
        });

    /// <summary>The debuff events of a fight (<c>applydebuff</c>, <c>applydebuffstack</c>, <c>removedebuff</c>), with report-relative timestamps.</summary>
    public IEnumerable<JsonNode> DebuffEvents(Fight fight) => Debuffs
        .SelectMany(debuff =>
        {
            var events = new List<(long At, JsonObject Event)>();
            void Add(long at, string type, int? stack = null)
            {
                var node = new JsonObject
                {
                    ["timestamp"] = fight.Start + at,
                    ["type"] = type,
                    ["sourceID"] = debuff.SourceId,
                    ["targetID"] = debuff.PlayerId,
                    ["abilityGameID"] = debuff.AbilityId,
                };
                if (stack is not null)
                {
                    node["stack"] = stack;
                }

                events.Add((at, node));
            }

            Add(debuff.AtMs, "applydebuff");
            if (debuff.Stacks > 1)
            {
                Add(debuff.AtMs, "applydebuffstack", debuff.Stacks);
            }

            if (debuff.DurationMs is { } duration)
            {
                Add(debuff.AtMs + duration, "removedebuff");
            }

            return events;
        })
        .OrderBy(item => item.At)
        .Select(item => (JsonNode)item.Event);

    /// <summary>The buff events of a fight (<c>applybuff</c>, <c>removebuff</c>), with report-relative timestamps.</summary>
    public IEnumerable<JsonNode> BuffEvents(Fight fight) => Buffs
        .SelectMany(buff =>
        {
            var events = new List<(long At, JsonObject Event)>();
            void Add(long at, string type) => events.Add((at, new JsonObject
            {
                ["timestamp"] = fight.Start + at,
                ["type"] = type,
                ["sourceID"] = buff.SourceId,
                ["targetID"] = buff.PlayerId,
                ["abilityGameID"] = buff.AbilityId,
            }));

            Add(buff.AtMs, "applybuff");
            if (buff.DurationMs is { } duration)
            {
                Add(buff.AtMs + duration, "removebuff");
            }

            return events;
        })
        .OrderBy(item => item.At)
        .Select(item => (JsonNode)item.Event);

    /// <summary>The interrupt events of a fight, one for each enemy cast that was interrupted, with report-relative timestamps.</summary>
    public IEnumerable<JsonNode> InterruptEvents(Fight fight) => EnemyCasts
        .Where(casting => casting.InterruptedAfterMs is not null)
        .OrderBy(casting => casting.AtMs + casting.InterruptedAfterMs)
        .Select(casting =>
        {
            var node = new JsonObject
            {
                ["timestamp"] = fight.Start + casting.AtMs + casting.InterruptedAfterMs,
                ["type"] = "interrupt",
                ["sourceID"] = casting.InterruptedBy ?? (Players.Count > 0 ? Players[0].Id : 1),
                ["targetID"] = casting.SourceId,
                ["abilityGameID"] = casting.InterruptedWith,
                ["extraAbilityGameID"] = casting.AbilityId,
            };
            if (casting.Instance > 0)
            {
                node["targetInstance"] = casting.Instance;
            }

            return (JsonNode)node;
        });

    private static JsonObject EnemyEvent(Fight fight, EnemyCasting casting, string type, long at, int target)
    {
        var node = new JsonObject
        {
            ["timestamp"] = fight.Start + at,
            ["type"] = type,
            ["sourceID"] = casting.SourceId,
            ["targetID"] = target,
            ["abilityGameID"] = casting.AbilityId,
        };
        if (casting.Instance > 0)
        {
            node["sourceInstance"] = casting.Instance;
        }

        return node;
    }

    /// <summary>What Warcraft Logs answers (with a 200) to a private report.</summary>
    public static JsonObject PrivateAnswer() => Errors("You do not have permission to view this report.");

    /// <summary>What Warcraft Logs answers (with a 200) to a report that doesn't exist.</summary>
    public static JsonObject NotFoundAnswer() => Errors("This report does not exist.");

    public static byte[] Bytes(JsonObject node) => Encoding.UTF8.GetBytes(node.ToJsonString());

    private static JsonObject Report(JsonObject report) => new()
    {
        ["data"] = new JsonObject
        {
            ["rateLimitData"] = new JsonObject { ["pointsSpentThisHour"] = 12.5, ["limitPerHour"] = 3600, ["pointsResetIn"] = 1800 },
            ["reportData"] = new JsonObject { ["report"] = report },
        },
    };

    private static JsonObject Errors(string message) => new()
    {
        ["errors"] = new JsonArray(new JsonObject { ["message"] = message }),
        ["data"] = new JsonObject { ["reportData"] = null },
    };

    /// <summary>
    /// A player taking damage, <paramref name="AtMs"/> from the fight's start: <paramref name="Amount"/> off their health and
    /// <paramref name="Absorbed"/> off their shields, which left them with <paramref name="HitPoints"/> of
    /// <paramref name="MaxHitPoints"/>. No <paramref name="HitPoints"/> is an event that carries no health, as some don't.
    /// <paramref name="ResourceActor"/> says whose health those are: 2 the target's (the player), 1 the source's.
    /// </summary>
    public sealed record DamageTaken(long AtMs, int PlayerId, int SourceId, int AbilityId, long? HitPoints, long MaxHitPoints = 1_000_000, int ResourceActor = 2, long Amount = 0, long Absorbed = 0);

    /// <summary>
    /// An enemy starting a cast, <paramref name="AtMs"/> from the fight's start. With no <see cref="CastMs"/> it is
    /// instant. <see cref="InterruptedAfterMs"/> says a player interrupted it that long after it began, so it never
    /// finished; <see cref="Unfinished"/> says it never finished for no reason the Log gives.
    /// </summary>
    public sealed record EnemyCasting(long AtMs, int SourceId, int AbilityId)
    {
        public int CastMs { get; init; }

        public int? InterruptedAfterMs { get; init; }

        /// <summary>Who interrupted it: an actor id, the first player when null.</summary>
        public int? InterruptedBy { get; init; }

        /// <summary>The ability they interrupted it with.</summary>
        public int InterruptedWith { get; init; } = 6552;

        public bool Unfinished { get; init; }

        /// <summary>Who the finished cast was on: an actor id, or -1 for nobody.</summary>
        public int TargetId { get; init; } = -1;

        /// <summary>Which copy of the enemy cast it, from 1, or 0 when there is only one.</summary>
        public int Instance { get; init; }
    }

    /// <summary>
    /// A player (or a pet) pressing an ability, <paramref name="AtMs"/> from the fight's start: instant with no
    /// <see cref="CastMs"/>.
    /// </summary>
    public sealed record PlayerCasting(long AtMs, int PlayerId, int AbilityId)
    {
        public int CastMs { get; init; }

        /// <summary>Who it was on: an actor id, or -1 for nobody.</summary>
        public int TargetId { get; init; } = -1;

        /// <summary>How full their mana was, in percent; null when the event says nothing of mana.</summary>
        public double? Mana { get; init; }

        /// <summary>The other resource they cast with (1 is rage, 3 energy), when <see cref="Mana"/> is null. 0 for none.</summary>
        public int Resource { get; init; }

        /// <summary>The host's second record of a press.</summary>
        public bool Fake { get; init; }

        /// <summary>A cast begun and never finished.</summary>
        public bool Unfinished { get; init; }
    }

    /// <summary>A dispel landing, <paramref name="AtMs"/> from the fight's start.</summary>
    public sealed record Dispelling(long AtMs, int SourceId, int AbilityId, int TargetId, int RemovedId);

    /// <summary>
    /// A debuff going on a player, <paramref name="AtMs"/> from the fight's start, and coming off <paramref name="DurationMs"/>
    /// later; with none it stays on.
    /// </summary>
    public sealed record Debuffing(long AtMs, int PlayerId, int SourceId, int AbilityId, long? DurationMs)
    {
        public int Stacks { get; init; } = 1;
    }

    /// <summary>
    /// A buff going on a player, <paramref name="AtMs"/> from the fight's start, and coming off <paramref name="DurationMs"/>
    /// later; with none it stays on.
    /// </summary>
    public sealed record Buffing(long AtMs, int PlayerId, int SourceId, int AbilityId, long? DurationMs);

    /// <summary>A player dying, <paramref name="AtMs"/> from the fight's start.</summary>
    public sealed record Death(long AtMs, int PlayerId, int SourceId, int AbilityId);

    /// <summary>A fight of the report. The defaults are a Mythic+ fight of Den of Nalorakk +24 cleared in 28:27.</summary>
    public sealed record Fight(
        int Id,
        int? Difficulty = 10,
        int? KeystoneLevel = 24,
        long? KeystoneTime = 1707000,
        string Zone = "Den of Nalorakk",
        long Start = 60000,
        long End = 1900000,
        IReadOnlyList<DungeonPull>? Pulls = null)
    {
        /// <summary>The game's id of the instance the fight was in (<c>gameZone.id</c>).</summary>
        public int ZoneId { get; init; } = SampleBossMods.DenOfNalorakk;

        /// <summary>The Pulls the fight header lists (<c>dungeonPulls</c>). None unless given.</summary>
        public IReadOnlyList<DungeonPull> Pulls { get; init; } = Pulls ?? [];

        public JsonObject ToNode() => new()
        {
            ["id"] = Id,
            ["name"] = Zone,
            ["difficulty"] = Difficulty,
            ["keystoneLevel"] = KeystoneLevel,
            ["keystoneTime"] = KeystoneTime,
            ["startTime"] = Start,
            ["endTime"] = End,
            ["gameZone"] = new JsonObject { ["id"] = ZoneId, ["name"] = Zone },
        };
    }

    /// <summary>
    /// A Pull of a fight's <c>dungeonPulls</c>, timed in milliseconds from the fight's start (the
    /// answer itself counts from the report's start). An <paramref name="EncounterId"/> of 0 is trash.
    /// </summary>
    public sealed record DungeonPull(string Name, int EncounterId, long StartMs, long EndMs)
    {
        /// <summary>The enemies the Pull lists (<c>enemyNPCs</c>) as (actor id, game id). None unless given.</summary>
        public IReadOnlyList<(int Id, int GameId)> Enemies { get; init; } = [];

        public JsonObject ToNode(long fightStart) => new()
        {
            ["id"] = 1,
            ["name"] = Name,
            ["encounterID"] = EncounterId,
            ["startTime"] = fightStart + StartMs,
            ["endTime"] = fightStart + EndMs,
            ["enemyNPCs"] = new JsonArray([.. Enemies.Select(enemy => (JsonNode)new JsonObject { ["id"] = enemy.Id, ["gameID"] = enemy.GameId })]),
        };
    }
}
