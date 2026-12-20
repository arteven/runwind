using Runwind.Core.Replay;
using Runwind.Core.Time;

namespace Runwind.Core.CombatLog;

/// <summary>An enemy's cast while its lines are still coming: begun, then finished or interrupted.</summary>
internal sealed class EnemyCastBuilder(LogTime time, int casterId, string caster, int abilityId, string ability)
{
    private LogTime? _end;
    private LogTime? _interruptedAt;

    public string Target { get; set; } = string.Empty;

    public void Finish(LogTime at, string target)
    {
        _end = at;
        Target = target;
    }

    public void Interrupt(LogTime at)
    {
        _end = at;
        _interruptedAt = at;
    }

    // The log marks no boss, so the caster is not said to be one.
    public EnemyCast Build() => new(time, casterId, caster, abilityId, ability) { Target = Target, End = _end, InterruptedAt = _interruptedAt };
}
