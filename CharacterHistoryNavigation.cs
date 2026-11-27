using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;

namespace InventorySlots;

public sealed partial class InventorySlotsPlugin
{
    private sealed partial class CharacterStatsPage
    {
        private readonly HashSet<string> _historySections = new(StringComparer.Ordinal);
        private readonly StringBuilder _historyBuilder = new();
        private PlayerProfile? _historyProfile;
        private CharacterHistoryData? _historyData;
        private int _historyLanguage = -1, _historyPage;
        private float _historyRefreshAt;
        private string? _historyText, _lastLiveText, _lastHistoryText;
        private string? _historyFullList, _historyAnchor;
        private string _historyQuery = "";
        private TMP_InputField? _historySearch;

        internal bool SearchFocused => _historySearch != null && _historySearch.isActiveAndEnabled && _historySearch.isFocused;

        private string GetHistoryText()
        {
            PlayerProfile? profile = Game.instance?.GetPlayerProfile();
            if (!ReferenceEquals(profile, _historyProfile))
            {
                _historyProfile = profile;
                _historyData = null;
                _historySections.Clear();
                SetHistoryList(null);
                _historyAnchor = null;
            }
            if (profile == null) return "";

            float now = Time.unscaledTime;
            if (_historyData == null || _historyLanguage != _uiLocalizationVersion || now >= _historyRefreshAt)
            {
                _historyData = new CharacterHistoryData(profile, LocalizeUi);
                _historyLanguage = _uiLocalizationVersion;
                _historyRefreshAt = now + 10f;
                _historyText = null;
            }
            if (_historyText == null)
            {
                _historyBuilder.Clear();
                _historyPage = AppendHistory(_historyBuilder, _historyData, _historySections, _historyFullList, _historyQuery, _historyPage);
                _historyText = _historyBuilder.ToString();
            }
            return _historyText;
        }

        private void ClickHistoryLink()
        {
            if (_historyData == null) return;
            if (_text.havePropertiesChanged) _text.ForceMeshUpdate();
            Camera? camera = _text.canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _text.canvas.worldCamera;
            int hit = TMP_TextUtilities.FindIntersectingLink(_text, GetUiMousePosition(), camera);
            if (hit < 0) return;
            string id = _text.textInfo.linkInfo[hit].GetLinkID();
            const string sectionPrefix = "history-section-", listPrefix = "history-list-";
            if (id == "history-jump")
                _historyAnchor = "history-heading";
            else if (id.StartsWith(sectionPrefix, StringComparison.Ordinal))
            {
                string section = id.Substring(sectionPrefix.Length);
                if (section is not ("journey" or "combat" or "craft" or "life")) return;
                if (!_historySections.Add(section))
                {
                    _historySections.Remove(section);
                    if (_historyFullList != null && HistoryListSection(_historyFullList) == section)
                        SetHistoryList(null);
                }
                _historyText = null;
                _historyAnchor = id;
            }
            else if (id.StartsWith(listPrefix, StringComparison.Ordinal))
            {
                string list = id.Substring(listPrefix.Length);
                if (!_historySections.Contains(HistoryListSection(list))) return;
                SetHistoryList(_historyFullList == list ? null : list);
                _historyAnchor = id;
            }
            else if (_historyFullList != null && (id == "history-prev" || id == "history-next"))
            {
                _historyPage = Mathf.Max(0, _historyPage + (id == "history-next" ? 1 : -1));
                _historyText = null;
                _historyAnchor = listPrefix + _historyFullList;
            }
            else return;
            RequestCharacterPageRefresh(StatsTab);
        }

        private void SetHistoryList(string? list)
        {
            _historyFullList = list;
            _historyPage = 0;
            _historyText = null;
            _historyQuery = "";
            if (_historySearch == null) return;
            _historySearch.SetTextWithoutNotify("");
            if (list == null)
            {
                if (_historySearch.isFocused) _historySearch.DeactivateInputField();
                _historySearch.gameObject.SetActive(false);
            }
        }

        private void ChangeHistorySearch(string value)
        {
            string query = value.Trim();
            if (_historyFullList == null || query == _historyQuery) return;
            _historyQuery = query;
            _historyPage = 0;
            _historyText = null;
            _historyAnchor = "history-list-" + _historyFullList;
            RequestCharacterPageRefresh(StatsTab);
        }

        private float LayoutHistorySearch(float width)
        {
            if (_historyFullList == null) return 8f;
            if (_historySearch == null)
            {
                _historySearch = CreatePanelSearchInput(_page, "Character history search", ChangeHistorySearch);
                ConfigurePanelSearchInputStyle(InventoryGui.instance, (RectTransform)_historySearch.transform, _historySearch);
            }
            _historySearch.gameObject.SetActive(true);
            SetTopLeftRectLayout((RectTransform)_historySearch.transform, new Vector2(16f, -4f), new Vector2(width, 30f));
            ((TMP_Text)_historySearch.placeholder).text = GetCraftingSearchPlaceholderText();
            return 42f;
        }

        private void ScrollToHistoryLink(string id, ScrollableTooltipBodyLayoutResult layout)
        {
            _text.ForceMeshUpdate();
            var info = _text.textInfo;
            for (int i = 0; i < info.linkCount; i++)
            {
                var link = info.linkInfo[i];
                if (link.GetLinkID() != id || link.linkTextLength == 0) continue;
                int line = info.characterInfo[link.linkTextfirstCharacterIndex].lineNumber;
                float delta = _scroll.Viewport!.rect.yMax - ViewportY(info.lineInfo[line].ascender);
                _scroll.ScrollRect!.StopMovement();
                ScrollableTooltipBody.ApplyPixelScrollPosition(_scroll, Mathf.Clamp(layout.ScrollOffset + delta, 0f, layout.MaxScroll), layout.MaxScroll);
                return;
            }
        }
    }
}
