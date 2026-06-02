#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;

namespace Zuto.FbxAvatarSetup
{
    internal static class FbxAvatarPrefabLifecycle
    {
        public static void EnsureExitedPrefabEditing(string prefabPath)
        {
            for (var i = 0; i < 8; i++)
            {
                if (PrefabStageUtility.GetCurrentPrefabStage() == null)
                    break;
                StageUtility.GoToMainStage();
            }
        }
    }
}
#endif