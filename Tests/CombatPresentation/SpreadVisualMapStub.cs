#if UNITY_EDITOR
// The isolated Spread fixture uses the built-in renderer and no dungeon map.
// Production MapRenderContext is compiled separately in the main Unity project.
namespace FightingAllstar.Rendering
{
    public class MapRenderContext : UnityEngine.MonoBehaviour
    {
        public static MapRenderContext Active => null;
        public void PrepareActor(UnityEngine.GameObject actor) { }
    }
}
#endif
