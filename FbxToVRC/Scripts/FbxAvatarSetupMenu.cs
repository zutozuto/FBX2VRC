#if UNITY_EDITOR
using UnityEditor;

namespace Zuto.FbxAvatarSetup
{
    public static class FbxAvatarSetupMenu
    {
        [MenuItem(FbxAvatarSetupDefines.MenuRoot, false, 0)]
        public static void OpenWindow()
        {
            EditorWindow.GetWindow<FbxAvatarSetupWindow>(false, FbxAvatarSetupDefines.WindowTitle, true);
        }
    }
}
#endif
