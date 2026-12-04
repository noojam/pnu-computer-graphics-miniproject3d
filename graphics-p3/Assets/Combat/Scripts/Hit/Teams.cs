// Which side a body is on. Everything on the bosses' side (a boss, Mirror Self's copies, Worrymaw's
// prying eyes) implements IEnemySide: their swings, shots and blasts pass through each other.
using UnityEngine;

namespace Combat
{
    /// <summary>Marker: this body fights on the bosses' side.</summary>
    public interface IEnemySide { }

    public static class Teams
    {
        public static bool IsEnemy(Component c) => c && c.GetComponent<IEnemySide>() != null;
    }
}
