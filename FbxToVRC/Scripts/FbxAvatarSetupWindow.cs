#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Zuto.FbxAvatarSetup
{
    public class FbxAvatarSetupWindow : EditorWindow
    {
        private enum Language
        {
            Chinese,
            Japanese,
            English,
            Korean
        }

        private static readonly string[] LanguageLabels = { "中文", "日本語", "English", "한국어" };

        private struct LocalizedText
        {
            public readonly string Chinese;
            public readonly string Japanese;
            public readonly string English;
            public readonly string Korean;

            public LocalizedText(string chinese, string japanese, string english, string korean)
            {
                Chinese = chinese;
                Japanese = japanese;
                English = english;
                Korean = korean;
            }

            public string Get(Language language)
            {
                return language switch
                {
                    Language.Japanese => Japanese,
                    Language.English => English,
                    Language.Korean => Korean,
                    _ => Chinese
                };
            }
        }

        private static readonly LocalizedText WindowHelpText = new LocalizedText(
            "将 FBX 拖入槽位后点击处理，自动导出材质贴图并转为 VRChat 预制件。",
            "FBXをスロットに入れて処理すると、マテリアルとテクスチャを出力し、VRChat用のPrefabに変換します。",
            "Drag FBX files into the slots and process them to export materials/textures and convert them into VRChat prefabs.",
            "FBX를 슬롯에 넣고 처리하면 머티리얼과 텍스처를 내보내고 VRChat 프리팹으로 변환합니다。");

        private static readonly LocalizedText PlaceInSceneText = new LocalizedText(
            "处理后放入场景",
            "処理後にシーンへ配置",
            "Place in scene after processing",
            "처리 후 씬에 배치");

        private static readonly LocalizedText ProcessText = new LocalizedText("处理", "処理", "Process", "처리");
        private static readonly LocalizedText AddSlotText = new LocalizedText("添加槽位", "スロット追加", "Add Slot", "슬롯 추가");
        private static readonly LocalizedText ClearSlotsText = new LocalizedText("清空槽位", "スロットをクリア", "Clear Slots", "슬롯 초기화");
        private static readonly LocalizedText ProcessAllText = new LocalizedText("处理全部已填充槽位", "入力済みスロットをすべて処理", "Process All Filled Slots", "채워진 슬롯 모두 처리");
        private static readonly LocalizedText DragDropHintText = new LocalizedText(
            "将 FBX 文件拖入此窗口自动填入空槽位",
            "FBXファイルをこのウィンドウにドラッグすると空きスロットに自動入力します",
            "Drag FBX files here to fill empty slots automatically",
            "FBX 파일을 이 창으로 드래그하면 빈 슬롯에 자동으로 들어갑니다");

        private static readonly LocalizedText ReminderTitleText = new LocalizedText("提醒", "確認", "Notice", "알림");
        private static readonly LocalizedText SuccessTitleText = new LocalizedText("完成", "完了", "Done", "완료");
        private static readonly LocalizedText ConfirmText = new LocalizedText("确认", "確認", "OK", "확인");
        private static readonly LocalizedText NoFbxText = new LocalizedText(
            "请先在槽位中指定 FBX 文件。",
            "まずスロットにFBXファイルを指定してください。",
            "Please assign an FBX file to at least one slot first.",
            "먼저 슬롯에 FBX 파일을 지정하세요.");
        private static readonly LocalizedText EmptySlotText = new LocalizedText(
            "槽位 {0} 为空，请先指定 FBX。",
            "スロット {0} は空です。先にFBXを指定してください。",
            "Slot {0} is empty. Please assign an FBX first.",
            "슬롯 {0} 이 비어 있습니다. 먼저 FBX를 지정하세요.");
        private static readonly LocalizedText InvalidFbxText = new LocalizedText(
            "槽位 {0} 不是有效的 FBX 资源。",
            "スロット {0} は有効なFBX資産ではありません。",
            "Slot {0} is not a valid FBX asset.",
            "슬롯 {0} 은 유효한 FBX 에셋이 아닙니다.");
        private static readonly LocalizedText SlotText = new LocalizedText("槽位 {0}", "スロット {0}", "Slot {0}", "슬롯 {0}");

        [SerializeField] private List<FbxSlot> slots = new List<FbxSlot>();
        [SerializeField] private bool placeInSceneAfterProcess = true;
        [SerializeField] private Language currentLanguage = Language.Chinese;

        private Vector2 scrollPos;

        [System.Serializable]
        private class FbxSlot
        {
            public Object fbxAsset;
        }

        private void OnEnable()
        {
            if (slots.Count == 0)
                ResetSlots();
        }

        private void ResetSlots()
        {
            slots.Clear();
            for (var i = 0; i < FbxAvatarSetupDefines.DefaultSlotCount; i++)
                slots.Add(new FbxSlot());
        }

        private void OnGUI()
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(FbxAvatarSetupDefines.WindowTitle, EditorStyles.boldLabel);
            GUILayout.FlexibleSpace();
            EditorGUILayout.LabelField("by ずっと子都", EditorStyles.miniLabel, GUILayout.Width(88));
            EditorGUILayout.EndHorizontal();

            DrawLanguageToolbar();
            EditorGUILayout.HelpBox(WindowHelpText.Get(currentLanguage), MessageType.Info);
            placeInSceneAfterProcess = EditorGUILayout.ToggleLeft(PlaceInSceneText.Get(currentLanguage), placeInSceneAfterProcess);
            GUILayout.Space(6);

            scrollPos = EditorGUILayout.BeginScrollView(scrollPos);
            for (var i = 0; i < slots.Count; i++)
            {
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField(string.Format(SlotText.Get(currentLanguage), i + 1), GUILayout.Width(52));
                slots[i].fbxAsset = EditorGUILayout.ObjectField(slots[i].fbxAsset, typeof(Object), false);
                if (GUILayout.Button(ProcessText.Get(currentLanguage), GUILayout.Width(48)))
                    ProcessSlot(i);
                EditorGUILayout.EndHorizontal();
            }
            EditorGUILayout.EndScrollView();

            GUILayout.Space(8);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button(AddSlotText.Get(currentLanguage)))
                slots.Add(new FbxSlot());
            if (GUILayout.Button(ClearSlotsText.Get(currentLanguage)))
                ResetSlots();
            if (GUILayout.Button(ProcessAllText.Get(currentLanguage)))
                ProcessAllFilledSlots();
            EditorGUILayout.EndHorizontal();

            HandleDragAndDrop();
        }

        private void DrawLanguageToolbar()
        {
            EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            currentLanguage = (Language)GUILayout.Toolbar((int)currentLanguage, LanguageLabels, GUILayout.Height(22));
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();
        }

        private void HandleDragAndDrop()
        {
            var rect = GUILayoutUtility.GetRect(0f, 40f, GUILayout.ExpandWidth(true));
            GUI.Box(rect, DragDropHintText.Get(currentLanguage));
            var evt = Event.current;
            if (!rect.Contains(evt.mousePosition))
                return;
            if (evt.type != EventType.DragUpdated && evt.type != EventType.DragPerform)
                return;

            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            if (evt.type != EventType.DragPerform)
                return;

            DragAndDrop.AcceptDrag();
            foreach (var obj in DragAndDrop.objectReferences)
            {
                if (!FbxAvatarSetupProcessor.TryGetFbxPath(obj, out _))
                    continue;

                var slot = FindEmptySlot();
                if (slot == null)
                {
                    slot = new FbxSlot();
                    slots.Add(slot);
                }

                slot.fbxAsset = obj;
            }

            evt.Use();
            Repaint();
        }

        private FbxSlot FindEmptySlot()
        {
            foreach (var slot in slots)
            {
                if (slot.fbxAsset == null)
                    return slot;
            }

            return null;
        }

        private void ProcessAllFilledSlots()
        {
            var any = false;
            for (var i = 0; i < slots.Count; i++)
            {
                if (slots[i].fbxAsset == null)
                    continue;

                any = true;
                ProcessSlot(i);
            }

            if (!any)
                EditorUtility.DisplayDialog(ReminderTitleText.Get(currentLanguage), NoFbxText.Get(currentLanguage), ConfirmText.Get(currentLanguage));
        }

        private void ProcessSlot(int index)
        {
            var slot = slots[index];
            if (slot.fbxAsset == null)
            {
                EditorUtility.DisplayDialog(ReminderTitleText.Get(currentLanguage), string.Format(EmptySlotText.Get(currentLanguage), index + 1), ConfirmText.Get(currentLanguage));
                return;
            }

            if (!FbxAvatarSetupProcessor.TryGetFbxPath(slot.fbxAsset, out var fbxPath))
            {
                EditorUtility.DisplayDialog(ReminderTitleText.Get(currentLanguage), string.Format(InvalidFbxText.Get(currentLanguage), index + 1), ConfirmText.Get(currentLanguage));
                return;
            }

            if (FbxAvatarSetupProcessor.Process(fbxPath, out var message, placeInSceneAfterProcess))
            {
                EditorUtility.DisplayDialog(SuccessTitleText.Get(currentLanguage), message, ConfirmText.Get(currentLanguage));
                return;
            }

            if (!string.IsNullOrEmpty(message))
                EditorUtility.DisplayDialog(ReminderTitleText.Get(currentLanguage), message, ConfirmText.Get(currentLanguage));
        }
    }
}
#endif