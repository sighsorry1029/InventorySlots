using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    // The cell captions, amounts and quality labels all inherit the grid's scale.
    // Let TMP handle SDF scaling normally whenever that scale is changing.
    private sealed class CraftingCellTextScale : MonoBehaviour
    {
        private float _lastScale;
        private bool _stable;
        private bool _materialChanged;
        private HashSet<TMP_Text> _labels = new();
        private HashSet<TMP_Text> _nextLabels = new();
        private readonly HashSet<TMP_Text> _madeStatic = new();
        private UnityAction? _onMaterialChanged;
        internal bool CellsChanged;

        private void OnEnable()
        {
            _lastScale = float.NaN;
            CellsChanged = true;
            _onMaterialChanged ??= () => _materialChanged = true;
            Canvas.preWillRenderCanvases += BeforeRender;
        }

        private void OnDisable()
        {
            Canvas.preWillRenderCanvases -= BeforeRender;
            if (gameObject.activeInHierarchy) ReleaseLabels();
        }

        private void OnDestroy() => ReleaseLabels();

        private void BeforeRender()
        {
            float scale = transform.lossyScale.y;
            bool stable = scale == _lastScale;
            _lastScale = scale;
            if (stable == _stable && !CellsChanged && !_materialChanged) return;

            _stable = stable;
            if (CellsChanged) BindLabels();
            CellsChanged = false;
            _materialChanged = false;
            foreach (TMP_Text text in _labels) SetTextStatic(text, stable);
        }

        private void BindLabels()
        {
            if (CraftingGrid.RecipeGrid == transform)
            {
                foreach (CraftingRecipeGridCell cell in CraftingRecipes.GridCells)
                {
                    Bind(cell.Name);
                    Bind(cell.Amount);
                    Bind(cell.Quality);
                }
            }
            foreach (TMP_Text old in _labels)
                if (!_nextLabels.Contains(old)) Release(old);
            (_labels, _nextLabels) = (_nextLabels, _labels);
            _nextLabels.Clear();
        }

        private void Bind(TMP_Text? text)
        {
            if (text != null && _nextLabels.Add(text) && !_labels.Contains(text))
                text.RegisterDirtyMaterialCallback(_onMaterialChanged);
        }

        private void SetTextStatic(TMP_Text text, bool stable)
        {
            if (!text || !text.isActiveAndEnabled || (text.isTextObjectScaleStatic && !_madeStatic.Contains(text))) return;
            if (stable && !text.isUsingLegacyAnimationComponent)
            {
                Material material = text.fontSharedMaterial;
                if (material && (!material.HasProperty(ShaderUtilities.ID_EnvMap) ||
                                 !material.GetTexture(ShaderUtilities.ID_EnvMap)))
                {
                    if (!text.isTextObjectScaleStatic)
                    {
                        text.isTextObjectScaleStatic = true;
                        _madeStatic.Add(text);
                    }
                    return;
                }
            }

            RestoreScale(text);
        }

        private void RestoreScale(TMP_Text text)
        {
            if (_madeStatic.Remove(text) && text && text.isTextObjectScaleStatic)
            {
                text.isTextObjectScaleStatic = false;
                // The setter registers even inactive text; preserve TMP's disabled queue state.
                if (!text.isActiveAndEnabled) TMP_UpdateManager.UnRegisterTextElementForRebuild(text);
            }
        }

        private void Release(TMP_Text text)
        {
            if (text) text.UnregisterDirtyMaterialCallback(_onMaterialChanged);
            RestoreScale(text!);
        }

        private void ReleaseLabels()
        {
            foreach (TMP_Text text in _labels) Release(text);
            _labels.Clear();
        }
    }
}
