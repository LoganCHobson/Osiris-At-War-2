using UnityEngine;

public interface IBattleBounds
{
    Rect Map { get; }
}

public static class BattleBounds
{
    public static IBattleBounds Current;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset() => Current = null;
}
