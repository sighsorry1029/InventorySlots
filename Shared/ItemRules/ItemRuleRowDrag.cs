using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

#if INVENTORY_SLOTS
namespace InventorySlots;
public sealed partial class InventorySlotsPlugin
#else
namespace InventoryActions;
public sealed partial class InventoryActionsPlugin
#endif
{
    private sealed partial class ItemRuleEditor
    {
        private ControllerRow? _pressedRow, _draggedRow;
        private RectTransform? _dropLine;
        private Vector2 _dragPointer;
        private Camera? _dragCamera;
        private int _dragPointerId;
        private int _dropBoundary = -1;

        // Attached only to the item's icon/name. Wheel events still bubble to the
        // viewport, and the EventSystem applies its normal drag threshold.
        private sealed class ItemRuleRowDrag : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
        {
            internal ItemRuleEditor Editor = null!;
            internal ControllerRow Row = null!;

            public void OnPointerDown(PointerEventData data)
            {
                if (data.button != PointerEventData.InputButton.Left || Editor._pressedRow != null) return;
                Editor.SetControllerActive(false);
                Editor._pressedRow = Row;
                Editor._dragPointerId = data.pointerId;
                Editor.ShowRowHighlight(Row);
            }

            public void OnPointerUp(PointerEventData data)
            {
                // The EventSystem delivers PointerUp before EndDrag on a drop.
                if (OwnsPress(data) && Editor._draggedRow == null) Editor.CancelRowDrag();
            }

            public void OnBeginDrag(PointerEventData data)
            {
                if (!OwnsPress(data) || Editor._controllerRows.Count < 2) return;
                Editor.Pin();
                Editor._scroll.StopMovement();
                Editor._draggedRow = Row;
                Editor._dragCamera = data.pressEventCamera;
                OnDrag(data);
            }

            public void OnDrag(PointerEventData data)
            {
                if (!OwnsPress(data) || Editor._draggedRow != Row) return;
                Editor._dragPointer = data.position;
                Editor.UpdateRowDrop(0f);
            }

            public void OnEndDrag(PointerEventData data)
            {
                if (!OwnsPress(data) || Editor._draggedRow != Row) return;
                OnDrag(data);
                Editor.FinishRowDrag(Row);
            }

            private bool OwnsPress(PointerEventData data) =>
                data.button == PointerEventData.InputButton.Left && Editor._pressedRow == Row && Editor._dragPointerId == data.pointerId;
        }

        private void ShowRowHighlight(ControllerRow row)
        {
            if (row.Highlight == null)
            {
                RectTransform overlay = Rect("RowHighlight", row.Background.rectTransform, Vector2.zero, Vector2.zero);
                overlay.SetAsFirstSibling();
                Stretch(overlay);
                row.Highlight = overlay.gameObject.AddComponent<Image>();
                row.Highlight.raycastTarget = false;
                row.Highlight.color = new Color(_gold.r, _gold.g, _gold.b, 0.28f);
            }
            row.Highlight.CrossFadeAlpha(1f, 0f, ignoreTimeScale: true);
        }

        private static void FadeRowHighlight(ControllerRow row, float duration) =>
            row.Highlight!.CrossFadeAlpha(0f, duration, ignoreTimeScale: true);

        private void UpdateRowDrop(float deltaTime)
        {
            Rect view = _viewport.rect;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_viewport, _dragPointer, _dragCamera, out Vector2 local)
                || !view.Contains(local))
            {
                _dropBoundary = -1;
                if (_dropLine != null) _dropLine.gameObject.SetActive(false);
                return;
            }

            float fromTop = view.yMax - local.y;
            float edge = Mathf.Min(RowHeight * 0.65f, view.height / 3f);
            float speed = Mathf.Clamp01((fromTop - view.height + edge) / edge) - Mathf.Clamp01((edge - fromTop) / edge);
            Vector2 offset = _content.anchoredPosition;
            offset.y = Mathf.Clamp(offset.y + speed * RowHeight * 8f * deltaTime, 0f, Mathf.Max(0f, _content.rect.height - view.height));
            _content.anchoredPosition = offset;
            _dropBoundary = Mathf.Clamp(Mathf.FloorToInt((offset.y + fromTop) / RowHeight + 0.5f), 0, _controllerRows.Count);

            if (_dropLine == null)
            {
                _dropLine = Rect("DropPosition", _viewport, Vector2.zero, Vector2.zero);
                Image line = _dropLine.gameObject.AddComponent<Image>();
                line.color = _gold;
                line.raycastTarget = false;
            }
            float lineY = Mathf.Clamp(_dropBoundary * RowHeight - offset.y - 1f, 0f, view.height - 2f);
            Frame(_dropLine, 0f, -lineY, view.width, 2f);
            _dropLine.gameObject.SetActive(true);
        }

        private void FinishRowDrag(ControllerRow row)
        {
            int boundary = _dropBoundary;
            CancelRowDrag();
            int from = _controllerRows.IndexOf(row);
            if (from < 0 || boundary < 0 || boundary == from || boundary == from + 1) return;
            if (Setting.Value != _snapshot) { LoadList(_restock, Pinned); return; }

            int to = boundary > from ? boundary - 1 : boundary;
            var order = _controllerRows.Select(r => r.Entry).ToList();
            order.RemoveAt(from);
            order.Insert(to, row.Entry);
            if (!SaveItemRuleDisplayOrder(_restock, order))
            {
                SetStatus(L("save_failed", "Could not save config."));
                return;
            }

            _controllerRows.RemoveAt(from);
            _controllerRows.Insert(to, row);
            for (int i = 0; i < _controllerRows.Count; i++)
            {
                RectTransform rect = _controllerRows[i].Background.rectTransform;
                rect.anchoredPosition = new Vector2(0f, -i * RowHeight);
                rect.SetSiblingIndex(i);
            }
            _controllerFocus.Row = to;
        }

        private void CancelRowDrag()
        {
            if (_pressedRow != null) FadeRowHighlight(_pressedRow, 0.3f);
            _pressedRow = null;
            _draggedRow = null;
            _dragCamera = null;
            _dropBoundary = -1;
            if (_dropLine != null) _dropLine.gameObject.SetActive(false);
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) CancelRowDrag();
        }
    }
}
