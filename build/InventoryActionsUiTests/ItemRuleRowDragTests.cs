using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace InventoryActions;

public sealed partial class InventoryActionsPlugin
{
    internal static void CheckItemRuleRowDrag(Action<bool, string> check)
    {
        ItemRuleEditor.CheckDrag(true, check);
        ItemRuleEditor.CheckDrag(false, check);
    }

    // The linked production component handles all input, insertion, scrolling and layout.
    // This host supplies its parent editor and an in-memory persistence boundary.
    private sealed partial class ItemRuleEditor
    {
        private const float RowHeight = 38f;
        private sealed record ControllerRow(char Entry, Image Background)
        {
            internal Image? Highlight;
        }
        private readonly List<ControllerRow> _controllerRows = new();
        private readonly ItemRuleControllerState _controllerFocus = new();
        private readonly RectTransform _viewport = new GameObject("Viewport").transform;
        private readonly RectTransform _content = new GameObject("Content").transform;
        private readonly ScrollRect _scroll = new();
        private readonly Color _gold = new(1, 1, 0);
        private const string _snapshot = "rules";
        private sealed class RuleSetting { internal string Value = _snapshot; }
        private readonly RuleSetting Setting = new();
        private bool _restock, Pinned, _failSave, _reloaded;
        private string _status = "";
        private readonly List<string> _writes = new();

        private bool SaveItemRuleDisplayOrder(bool restock, List<char> order)
        {
            if (restock != _restock) throw new Exception("wrong panel saved");
            if (_failSave) return false;
            _writes.Add(new string(order.ToArray()));
            return true;
        }
        private void SetStatus(string text) => _status = text;
        private void Pin() => Pinned = true;
        private void SetControllerActive(bool active) { }
        private void LoadList(bool restock, bool pin) => _reloaded = true;
        private static string L(string key, string fallback) => fallback;
        private static RectTransform Rect(string name, Transform parent, Vector2 size, Vector2 position)
        {
            var rect = new GameObject(name).transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
            return rect;
        }
        private static void Frame(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
        }
        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        internal static void CheckDrag(bool restock, Action<bool, string> check)
        {
            var editor = new ItemRuleEditor { _restock = restock };
            editor._viewport.sizeDelta = new Vector2(240, RowHeight * 3);
            editor._content.sizeDelta = new Vector2(240, RowHeight * 5);
            var handles = new Dictionary<char, ItemRuleRowDrag>();
            foreach (char name in "ABCDE")
            {
                var rect = Rect(name.ToString(), editor._content, new Vector2(240, RowHeight), new Vector2(0, -handles.Count * RowHeight));
                var row = new ControllerRow(name, rect.gameObject.AddComponent<Image>());
                editor._controllerRows.Add(row);
                handles[name] = new ItemRuleRowDrag { Editor = editor, Row = row };
            }
            PointerEventData Pointer(float distanceFromTop, int id = 1) => new() { position = new Vector2(5, -distanceFromTop), pointerId = id };
            string Visible() => new(editor._controllerRows.Select(r => r.Entry).ToArray());
            var first = handles['A'];
            var third = handles['C'];
            var next = Pointer(RowHeight * 2.8f);
            var top = Pointer(1f);

            void PressAndDrag(ItemRuleRowDrag handle, PointerEventData data)
            {
                handle.OnPointerDown(data);
                handle.OnBeginDrag(data);
            }
            void ReleaseDrag(ItemRuleRowDrag handle, PointerEventData data)
            {
                // Unity releases the press target before ending the drag.
                handle.OnPointerUp(data);
                handle.OnEndDrag(data);
            }
            bool Faded(Image highlight) => highlight.Fades.Last() == (0f, 0.3f, true);
            var right = Pointer(5f);
            right.button = PointerEventData.InputButton.Right;
            PressAndDrag(first, right);
            check(!editor.Pinned && editor._draggedRow == null && first.Row.Highlight == null, "right press and drag ignored");
            first.OnPointerDown(top);
            Image feedback = first.Row.Highlight!;
            check(feedback != null && feedback.color == new Color(editor._gold.r, editor._gold.g, editor._gold.b, 0.28f)
                && !feedback.raycastTarget && feedback.rectTransform.parent == first.Row.Background.transform,
                "left button down shows a passive gold highlight on the source row");
            check(!editor.Pinned && editor._draggedRow == null && editor._writes.Count == 0 && editor._dropLine == null,
                "press below threshold leaves preview, order and insertion marker alone");
            first.OnPointerUp(Pointer(5, id: 2));
            check(!Faded(feedback!), "another pointer cannot release the held highlight");
            first.OnPointerUp(top);
            check(Faded(feedback!) && Visible() == "ABCDE" && editor._writes.Count == 0, "click release requests a short unscaled fade without saving");

            PressAndDrag(first, top);
            check(first.Row.Highlight == feedback && feedback!.Fades.Last() == (1f, 0f, true),
                "another press restores full visibility and reuses the row highlight");
            first.OnDrag(next);
            check(editor.Pinned && editor._dropLine!.gameObject.activeSelf && !editor._dropLine.gameObject.GetComponent<Image>()!.raycastTarget, "drag pins list and shows passive marker");
            ReleaseDrag(first, Pointer(1f, id: 2));
            check(editor._draggedRow == first.Row && editor._writes.Count == 0, "another pointer cannot finish a drag");
            first.OnPointerUp(next);
            check(!Faded(feedback!), "pointer up keeps drag source lit until EndDrag");
            first.OnEndDrag(next);
            check(Faded(feedback!), "drop fades the same highlight after moving the row");
            check(Visible() == "BCADE" && editor._writes.Single() == Visible() && editor._controllerFocus.Row == 2, "downward insertion saves once and focuses moved item");
            check(editor._controllerRows.Select((r, i) => r.Background.rectTransform.anchoredPosition.y == -i * RowHeight && r.Background.rectTransform.GetSiblingIndex() == i).All(ok => ok), "visual row bounds and siblings follow saved order");

            PressAndDrag(first, next);
            ReleaseDrag(first, top);
            check(Visible() == "ABCDE" && editor._writes.Count == 2 && editor._controllerFocus.Row == 0, "upward insertion restores initial order");
            PressAndDrag(first, top);
            ReleaseDrag(first, Pointer(RowHeight - 1));
            PressAndDrag(first, top);
            ReleaseDrag(first, Pointer(-5));
            PressAndDrag(first, top);
            editor.OnApplicationFocus(false);
            first.OnEndDrag(next);
            check(Visible() == "ABCDE" && editor._writes.Count == 2 && !editor._dropLine!.gameObject.activeSelf, "adjacent, outside or cancelled drop never saves");
            check(Faded(feedback!), "focus loss releases held feedback");

            var bottom = Pointer(editor._viewport.rect.height - 1);
            PressAndDrag(first, top);
            first.OnDrag(bottom);
            for (int i = 0; i < 15; i++) editor.UpdateRowDrop(1f / 30);
            check(editor._content.anchoredPosition.y == RowHeight * 2 && editor._writes.Count == 2, "stationary bottom edge scrolls to last row before release");
            ReleaseDrag(first, bottom);
            check(Visible() == "BCDEA" && editor._writes.Count == 3, "drop below last row");
            PressAndDrag(first, bottom);
            first.OnDrag(top);
            for (int i = 0; i < 15; i++) editor.UpdateRowDrop(1f / 30);
            check(editor._content.anchoredPosition.y == 0, "stationary top edge scrolls to first row");
            ReleaseDrag(first, top);
            check(Visible() == "ABCDE" && editor._writes.Count == 4, "drop above first row");

            editor._failSave = true;
            PressAndDrag(third, next);
            ReleaseDrag(third, top);
            check(Visible() == "ABCDE" && editor._writes.Count == 4 && editor._status.Length > 0, "failed save leaves visible order intact");
            editor.Setting.Value = "external edit";
            PressAndDrag(third, next);
            ReleaseDrag(third, top);
            check(editor._reloaded && Visible() == "ABCDE" && editor._writes.Count == 4, "changed rule snapshot cancels and reloads before persistence");

            editor._controllerRows.RemoveRange(1, editor._controllerRows.Count - 1);
            PressAndDrag(first, top);
            check(editor._draggedRow == null && !Faded(feedback!), "single row still highlights on press");
            first.OnPointerUp(top);
            check(Faded(feedback!) && editor._writes.Count == 4, "single row fades without triggering a reorder");
        }
    }
}
