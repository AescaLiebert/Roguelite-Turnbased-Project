#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Studio;
using FightingAllstar.Presentation;
using FightingAllstar.Presentation.Content;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace FightingAllstar.EditorTools.CharacterCreatorStudio
{
    public sealed partial class CharacterCreatorStudioWindow
    {
        private const string StatTableStatus = "Enter or Tab accepts a cell edit. Save stat edits or Ctrl+S commits pending cells across all filters.";

        private sealed class StatTableColumn
        {
            public readonly StatId Stat;
            public readonly string Title, Property;
            public readonly bool Percent;

            public StatTableColumn(StatId stat, string title, string property, bool percent = false)
            {
                Stat = stat;
                Title = title;
                Property = percent ? "SecondaryStats." + property : property;
                Percent = percent;
            }
        }

        private static readonly StatTableColumn[] StatTableColumns =
        {
            new StatTableColumn(StatId.Attack, "Attack", "attack"),
            new StatTableColumn(StatId.Defense, "Defense", "defense"),
            new StatTableColumn(StatId.MaxHealth, "Health", "health"),
            new StatTableColumn(StatId.CombatClass, "Base CC", "Classpower"),
            new StatTableColumn(StatId.Pierce, "Pierce", "PierceRate", true),
            new StatTableColumn(StatId.Resistance, "Resistance", "Resistance", true),
            new StatTableColumn(StatId.Regeneration, "Regeneration", "Regenerate", true),
            new StatTableColumn(StatId.CritChance, "Crit chance", "CritChance", true),
            new StatTableColumn(StatId.CritDamage, "Crit damage", "CritDmg", true),
            new StatTableColumn(StatId.CritResistance, "Crit resistance", "CritResistance", true),
            new StatTableColumn(StatId.CritDefense, "Crit defense", "CritDefense", true),
            new StatTableColumn(StatId.Recovery, "Recovery", "RecoveryRate", true),
            new StatTableColumn(StatId.BlockChance, "Block chance", "BlockChance", true),
            new StatTableColumn(StatId.BlockPower, "Block power", "BlockPower", true),
            new StatTableColumn(StatId.LifeSteal, "Life steal", "LifeSteal", true),
            new StatTableColumn(StatId.Evade, "Evade", "EvadeRate", true),
            new StatTableColumn(StatId.Perception, "Perception", "PerceptionRate", true),
            new StatTableColumn(StatId.Control, "Control", "ControlRate", true),
            new StatTableColumn(StatId.Avoidance, "Avoidance", "AvoidanceRate", true)
        };

        [Serializable]
        private sealed class StatTableEdit
        {
            public CharacterObject Source;
            public StatId Stat;
            public int Original, Value;
        }

        private sealed class StatTableRow
        {
            public CharacterObject Source;
            public StatBlock Saved, Values;
            public string Name, Id, Path, EditBlock;
        }

        private sealed class StatTableCell : TextField
        {
            public StatTableRow Row;
            public StatTableColumn Column;
            public VisualElement Input;
        }

        private sealed class StatTableHeader : VisualElement
        {
            public readonly StatTableColumn Column;
            public readonly Label Median;
            public readonly VisualElement Chart, MedianMarker;
            public readonly VisualElement[] Bars = new VisualElement[9];

            public StatTableHeader(StatTableColumn column)
            {
                Column = column;
                AddToClassList("studio-stat-header");
                Body(this, column.Title + (column.Percent ? " %" : ""), "studio-stat-column-title");
                Median = Body(this, "", "studio-stat-median");
                Chart = new VisualElement();
                Chart.AddToClassList("studio-stat-frequency");
                Add(Chart);
                for (var i = 0; i < Bars.Length; i++)
                {
                    Bars[i] = new VisualElement { pickingMode = PickingMode.Ignore };
                    Bars[i].AddToClassList("studio-stat-frequency-bar");
                    Chart.Add(Bars[i]);
                }
                MedianMarker = new VisualElement { pickingMode = PickingMode.Ignore };
                MedianMarker.AddToClassList("studio-stat-median-marker");
                Chart.Add(MedianMarker);
            }
        }

        private sealed class StatTableDistribution
        {
            public readonly double Median;
            public readonly int Min, Max;
            public readonly int[] Bins = new int[9];
            public readonly Dictionary<int, (int count, double percentile)> Frequencies =
                new Dictionary<int, (int count, double percentile)>();

            public StatTableDistribution(int[] sorted)
            {
                Min = sorted[0];
                Max = sorted[sorted.Length - 1];
                Median = ((double)sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2;
                var position = 0;
                foreach (var group in sorted.GroupBy(value => value))
                {
                    var count = group.Count();
                    Frequencies.Add(group.Key, (count, (position + count / 2d) / sorted.Length));
                    var bin = Math.Min(Bins.Length - 1, (int)(Position(group.Key) * Bins.Length));
                    Bins[bin] += count;
                    position += count;
                }
            }

            public double Position(double value) => Min == Max ? 0.5 : (value - Min) / ((double)Max - Min);
        }

        [SerializeField] private List<StatTableEdit> _statTableEdits = new List<StatTableEdit>();
        [SerializeField] private string _statTableReturnPage = "overview";
        [SerializeField] private string _statTableSearch = "";
        [SerializeField] private int _statTablePhase, _statTableSubPhase, _statTableGroup;
        [SerializeField] private bool _statTableHeatmap = true;
        private MultiColumnListView _statTable;
        private List<StatTableRow> _statTableRoster;
        private Label _statTableCount, _statTableEmpty;
        private Button _statTableSave, _statTableDiscard;
        private readonly Dictionary<StatId, StatTableDistribution> _statTableDistributions =
            new Dictionary<StatId, StatTableDistribution>();
        private static readonly Color StatTableLow = new Color32(76, 146, 247, 255);
        private static readonly Color StatTableHigh = new Color32(244, 163, 76, 255);
        private static readonly Color StatTableNeutral = new Color32(151, 172, 200, 255);

        private bool ShowStatTable()
        {
            var host = rootVisualElement.Q<VisualElement>("studio-stat-table-host");
            var active = _page == "stats";
            var tab = rootVisualElement.Q<Button>("studio-tab-stats");
            tab.text = active ? "Back to kit" : "Stat Table";
            tab.EnableInClassList("studio-active", active);
            rootVisualElement.Q<VisualElement>("studio-navigation-split").style.display = active ? DisplayStyle.None : DisplayStyle.Flex;
            host.style.display = active ? DisplayStyle.Flex : DisplayStyle.None;
            if (!active)
            {
                host.Clear();
                _statTable = null;
                return false;
            }

            DisposePreviews();
            host.Clear();
            BuildStatTable(host);
            RefreshSaveState();
            RefreshProblems();
            ApplyEditorFont();
            return true;
        }

        private void BuildStatTable(VisualElement host)
        {
            var title = Row(host);
            Heading(title, "Character Stat Table").AddToClassList("studio-grow");
            _statTableDiscard = Button(title, "Discard edits", () =>
            {
                _statTableEdits.Clear();
                RefreshStatTableRoster();
            });
            _statTableSave = Button(title, "Save stat edits", () => Guard(SaveStatTableEdits));
            _statTableSave.AddToClassList("studio-primary");

            var filters = Row(host);
            filters.AddToClassList("studio-stat-filters");
            var search = new TextField("Find character") { value = _statTableSearch };
            filters.Add(search);
            search.RegisterValueChangedCallback(e => { _statTableSearch = e.newValue; FilterStatTable(); });
            var phases = Enum.GetValues(typeof(CharacterMainPhase)).Cast<CharacterMainPhase>().Select(CharacterPhaseRules.MainPhaseLabel);
            var subPhases = Enum.GetValues(typeof(CharacterSubPhase)).Cast<CharacterSubPhase>().Select(CharacterPhaseRules.SubPhaseLabel);
            AddStatTableFilter(filters, "Phase", new[] { "All phases" }.Concat(phases), _statTablePhase,
                index => { _statTablePhase = index; FilterStatTable(); });
            AddStatTableFilter(filters, "Sub-Phase", new[] { "All sub-phases" }.Concat(subPhases), _statTableSubPhase,
                index => { _statTableSubPhase = index; FilterStatTable(); });
            AddStatTableFilter(filters, "Stats", new[] { "Primary", "Secondary", "All stats" }, _statTableGroup,
                index => { _statTableGroup = index; SetStatTableColumns(); });

            var summary = Row(host);
            _statTableCount = Body(summary, "", "studio-stat-count");
            _statTableCount.AddToClassList("studio-grow");
            var heatmap = new Toggle("Median colors") { value = _statTableHeatmap, tooltip = "Color intensity shows how far a value ranks from the middle of the filtered roster." };
            summary.Add(heatmap);
            var low = Body(summary, "Below median", "studio-stat-legend");
            low.AddToClassList("studio-stat-low");
            var high = Body(summary, "Above median", "studio-stat-legend");
            high.AddToClassList("studio-stat-high");
            low.style.display = high.style.display = _statTableHeatmap ? DisplayStyle.Flex : DisplayStyle.None;
            heatmap.RegisterValueChangedCallback(e =>
            {
                _statTableHeatmap = e.newValue;
                low.style.display = high.style.display = e.newValue ? DisplayStyle.Flex : DisplayStyle.None;
                UpdateStatTableColors();
            });

            _statTable = new MultiColumnListView
            {
                name = "studio-stat-grid",
                fixedItemHeight = 46,
                horizontalScrollingEnabled = true,
                sortingMode = ColumnSortingMode.Custom,
                selectionType = SelectionType.None,
                showAlternatingRowBackgrounds = AlternatingRowBackground.ContentOnly
            };
            _statTable.AddToClassList("studio-stat-table");
            _statTable.columns.Add(new Column
            {
                name = "character", title = "Character", width = 234, minWidth = 160, optional = false,
                makeCell = () =>
                {
                    var entry = new VisualElement();
                    entry.AddToClassList("studio-stat-character");
                    entry.Add(CharacterIconView.Create(null, 36));
                    Body(entry, "", "studio-stat-character-name");
                    return entry;
                },
                bindCell = (element, index) =>
                {
                    var row = (StatTableRow)_statTable.itemsSource[index];
                    CharacterIconView.Bind(element.Q("character-icon"), row.Source);
                    var label = element.Q<Label>(className: "studio-stat-character-name");
                    label.text = row.Name;
                    element.tooltip = row.Name + "\n" + row.Id + "\n" + row.Path + (row.EditBlock == null ? "" : "\n" + row.EditBlock);
                    label.EnableInClassList("studio-stat-readonly", row.EditBlock != null);
                }
            });
            AddStatTableTextColumn("phase", "Phase", 123, row => CharacterPhaseRules.MainPhaseLabel(row.Source.MainPhase));
            AddStatTableTextColumn("subPhase", "Sub-Phase", 100, row => CharacterPhaseRules.SubPhaseLabel(row.Source.SubPhase));
            foreach (var stat in StatTableColumns)
            {
                _statTable.columns.Add(new Column
                {
                    name = stat.Stat.ToString(), title = stat.Title, width = stat.Percent ? 128 : 109, minWidth = 86,
                    makeHeader = () =>
                    {
                        var header = new StatTableHeader(stat);
                        UpdateStatTableHeader(header);
                        return header;
                    },
                    makeCell = () =>
                    {
                        var cell = new StatTableCell { Column = stat, isDelayed = true, name = "stat-" + stat.Stat };
                        cell.AddToClassList("studio-stat-cell");
                        cell.Input = cell.Q(className: TextField.inputUssClassName) ?? cell.Q(className: "unity-base-field__input");
                        cell.Input?.AddToClassList("studio-stat-editor");
                        cell.RegisterValueChangedCallback(e => CommitStatTableCell(cell, e.newValue));
                        return cell;
                    },
                    bindCell = (element, index) =>
                    {
                        var cell = (StatTableCell)element;
                        cell.Row = (StatTableRow)_statTable.itemsSource[index];
                        cell.SetValueWithoutNotify(FormatStatTableValue(cell.Row.Values.Get(stat.Stat), stat));
                        cell.isReadOnly = cell.Row.EditBlock != null || !CanSaveStatTable();
                        UpdateStatTableCell(cell);
                    },
                    unbindCell = (element, _) => ((StatTableCell)element).Row = null
                });
            }
            _statTable.columnSortingChanged += SortStatTable;
            host.Add(_statTable);
            _statTableEmpty = Body(host, "No characters match these filters.", "studio-stat-empty");
            SetStatTableColumns();
            RefreshStatTableRoster();
        }

        private static void AddStatTableFilter(VisualElement parent, string label, IEnumerable<string> options, int index, Action<int> apply)
        {
            var field = new DropdownField(label, options.ToList(), index);
            parent.Add(field);
            field.RegisterValueChangedCallback(_ => apply(field.index));
        }

        private void AddStatTableTextColumn(string name, string title, int width, Func<StatTableRow, string> getText)
        {
            _statTable.columns.Add(new Column
            {
                name = name, title = title, width = width, minWidth = 68, optional = false,
                makeCell = () => new Label(),
                bindCell = (element, index) => ((Label)element).text = getText((StatTableRow)_statTable.itemsSource[index])
            });
        }

        private void SetStatTableColumns()
        {
            foreach (var stat in StatTableColumns)
                _statTable.columns[stat.Stat.ToString()].visible = _statTableGroup == 2 || stat.Percent == (_statTableGroup == 1);
            if (_statTable.sortedColumns.Any(sort => sort.column != null && !sort.column.visible))
                _statTable.sortColumnDescriptions.Clear();
        }

        private void RefreshStatTableRoster()
        {
            _statTableRoster = CharacterObjectRegistrySO.LoadAll()
                .Where(source => source != null && EditorUtility.IsPersistent(source))
                .GroupBy(source => source.GetEntityId()).Select(group => CreateStatTableRow(group.First()))
                .OrderBy(row => row.Name, StringComparer.OrdinalIgnoreCase).ThenBy(row => row.Path, StringComparer.Ordinal).ToList();
            FilterStatTable();
        }

        private StatTableRow CreateStatTableRow(CharacterObject source)
        {
            var row = new StatTableRow
            {
                Source = source, Name = string.IsNullOrWhiteSpace(source.FighterName) ? source.name : source.FighterName,
                Id = source.DefinitionId ?? "", Path = AssetDatabase.GetAssetPath(source)
            };
            try { row.Saved = ReadStatTableStats(source); }
            catch (Exception e)
            {
                row.Saved = CharacterObjectCatalogBuilder.ReadNativeBaseStats(source);
                row.EditBlock = e.Message;
            }
            row.EditBlock ??= StatTableEditBlock(source);
            row.Values = row.Saved.Clone();
            foreach (var edit in _statTableEdits.Where(edit => edit.Source == source))
                row.Values.Set(edit.Stat, edit.Value);
            return row;
        }

        private void FilterStatTable()
        {
            var search = (_statTableSearch ?? "").Trim();
            _statTable.itemsSource = _statTableRoster.Where(row =>
                (_statTablePhase == 0 || (int)row.Source.MainPhase == _statTablePhase - 1) &&
                (_statTableSubPhase == 0 || (int)row.Source.SubPhase == _statTableSubPhase - 1) &&
                (row.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 ||
                 row.Id.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
            UpdateStatTableMedians();
            SortStatTable();
            _statTableEmpty.style.display = _statTable.itemsSource.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void SortStatTable()
        {
            if (!(_statTable.itemsSource is List<StatTableRow> rows)) return;
            var sort = _statTable.sortedColumns.FirstOrDefault();
            var key = sort?.columnName ?? "character";
            var stat = StatTableColumns.FirstOrDefault(column => column.Stat.ToString() == key);
            var direction = sort?.direction == SortDirection.Descending ? -1 : 1;
            rows.Sort((a, b) =>
            {
                var name = StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
                var comparison = key switch
                {
                    "character" => name,
                    "phase" => a.Source.MainPhase.CompareTo(b.Source.MainPhase),
                    "subPhase" => a.Source.SubPhase.CompareTo(b.Source.SubPhase),
                    _ => stat == null ? name : a.Values.Get(stat.Stat).CompareTo(b.Values.Get(stat.Stat))
                };
                if (comparison != 0) return direction * comparison;
                return name != 0 ? name : StringComparer.Ordinal.Compare(a.Path, b.Path);
            });
            _statTable.RefreshItems();
        }

        private void CommitStatTableCell(StatTableCell cell, string text)
        {
            var row = cell.Row;
            if (row == null || cell.isReadOnly) return;
            var stat = cell.Column;
            var number = (text ?? "").Trim();
            if (stat.Percent && number.EndsWith("%", StringComparison.Ordinal)) number = number.Substring(0, number.Length - 1).Trim();
            var scale = stat.Percent ? 100 : 1;
            if (!decimal.TryParse(number, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed) ||
                parsed < int.MinValue / (decimal)scale || parsed > int.MaxValue / (decimal)scale ||
                parsed * scale != decimal.Truncate(parsed * scale) || !IsValidStatTableValue(stat, (int)(parsed * scale)))
            {
                cell.SetValueWithoutNotify(FormatStatTableValue(row.Values.Get(stat.Stat), stat));
                SetStatus("Invalid " + stat.Title + " for " + row.Name + ". Enter " + StatTableInputHint(stat) + ".");
                return;
            }

            var value = (int)(parsed * scale);
            cell.SetValueWithoutNotify(FormatStatTableValue(value, stat));
            if (value == row.Values.Get(stat.Stat)) return;
            var original = row.Saved.Get(stat.Stat);
            var edit = _statTableEdits.Find(item => item.Source == row.Source && item.Stat == stat.Stat);
            if (value == original)
            {
                if (edit != null) _statTableEdits.Remove(edit);
            }
            else if (edit != null)
            {
                edit.Original = original;
                edit.Value = value;
            }
            else _statTableEdits.Add(new StatTableEdit { Source = row.Source, Stat = stat.Stat, Original = original, Value = value });
            row.Values.Set(stat.Stat, value);
            UpdateStatTableMedians();
        }

        private void UpdateStatTableMedians()
        {
            var rows = (List<StatTableRow>)_statTable.itemsSource;
            _statTableDistributions.Clear();
            foreach (var stat in StatTableColumns)
            {
                var sorted = rows.Select(row => row.Values.Get(stat.Stat)).OrderBy(value => value).ToArray();
                if (sorted.Length > 0) _statTableDistributions.Add(stat.Stat, new StatTableDistribution(sorted));
            }
            var pending = _statTableEdits.Count;
            _statTableCount.text = rows.Count + " of " + _statTableRoster.Count + " characters   ·   Level 1 base stats" +
                (pending > 0 ? "   ·   " + pending + (pending == 1 ? " pending cell" : " pending cells") : "");
            _statTableSave.SetEnabled(pending > 0 && CanSaveStatTable());
            _statTableDiscard.SetEnabled(pending > 0);
            _statTable.Query<StatTableHeader>().ForEach(UpdateStatTableHeader);
            UpdateStatTableColors();
        }

        private void UpdateStatTableHeader(StatTableHeader header)
        {
            var column = header.Column;
            if (!_statTableDistributions.TryGetValue(column.Stat, out var distribution))
            {
                header.Median.text = "Median —";
                header.Chart.style.visibility = Visibility.Hidden;
                header.tooltip = null;
                return;
            }
            header.Chart.style.visibility = Visibility.Visible;
            header.Median.text = "Median " + FormatStatTableValue(distribution.Median, column, true);
            var median = distribution.Position(distribution.Median);
            var tallest = distribution.Bins.Max();
            for (var i = 0; i < header.Bars.Length; i++)
            {
                var bar = header.Bars[i];
                var count = distribution.Bins[i];
                var position = (i + 0.5) / header.Bars.Length;
                bar.style.height = count == 0 ? 0 : Math.Max(2, 17f * count / tallest);
                bar.style.backgroundColor = i <= median * header.Bars.Length && i + 1 >= median * header.Bars.Length
                    ? StatTableNeutral : position < median ? StatTableLow : StatTableHigh;
            }
            header.MedianMarker.style.left = Length.Percent((float)(median * 100));
            header.tooltip = "Frequency across the filtered roster, including pending edits. Taller bars contain more characters. " +
                "Range " + FormatStatTableValue(distribution.Min, column, true) + "–" + FormatStatTableValue(distribution.Max, column, true) + ".";
        }

        private void UpdateStatTableColors() => _statTable.Query<StatTableCell>().ForEach(UpdateStatTableCell);

        private void UpdateStatTableCell(StatTableCell cell)
        {
            if (cell.Row == null) return;
            var stat = cell.Column;
            var row = cell.Row;
            var value = row.Values.Get(stat.Stat);
            cell.EnableInClassList("studio-stat-pending", _statTableEdits.Exists(edit => edit.Source == row.Source && edit.Stat == stat.Stat));
            var input = cell.Input ?? cell;
            input.style.backgroundColor = StyleKeyword.Null;
            input.style.borderLeftColor = StyleKeyword.Null;
            cell.tooltip = row.EditBlock ?? stat.Title;
            if (!_statTableDistributions.TryGetValue(stat.Stat, out var stats) || !stats.Frequencies.TryGetValue(value, out var frequency)) return;
            var delta = value - stats.Median;
            var displayDelta = (delta / (stat.Percent ? 100 : 1)).ToString("+0.###;-0.###;0", CultureInfo.InvariantCulture);
            cell.tooltip = stat.Title + " · Median " + FormatStatTableValue(stats.Median, stat, true) + " · " +
                displayDelta + (stat.Percent ? " pp" : "") + "\n" + frequency.count +
                (frequency.count == 1 ? " character has" : " characters have") + " this value · Percentile " +
                (frequency.percentile * 100).ToString("0", CultureInfo.InvariantCulture) +
                (row.EditBlock == null ? "" : "\n" + row.EditBlock);
            if (!_statTableHeatmap || delta == 0) return;
            var intensity = 0.28f + 0.44f * (float)(Math.Abs(frequency.percentile - 0.5) * 2);
            var color = delta < 0 ? StatTableLow : StatTableHigh;
            input.style.backgroundColor = Color.Lerp(new Color32(20, 28, 40, 255), color, intensity);
            input.style.borderLeftColor = Color.Lerp(new Color32(20, 28, 40, 255), color, intensity + 0.2f);
        }

        private static string FormatStatTableValue(double value, StatTableColumn stat, bool median = false) =>
            (value / (stat.Percent ? 100 : 1)).ToString(stat.Percent ? "0.###" : "0.#", CultureInfo.InvariantCulture) +
            (median && stat.Percent ? "%" : "");

        private static string StatTableInputHint(StatTableColumn stat) =>
            stat.Percent ? "a percentage with up to two decimal places" :
            stat.Stat == StatId.MaxHealth ? "a positive whole number" : "a nonnegative whole number";

        private static bool IsValidStatTableValue(StatTableColumn stat, int value)
        {
            if (stat.Percent) return Mathf.RoundToInt(value / 100f * 100f) == value;
            return value >= (stat.Stat == StatId.MaxHealth ? 1 : 0) && Mathf.RoundToInt(value) == value;
        }

        private static bool CanSaveStatTable() => !EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling;

        private string StatTableEditBlock(CharacterObject source)
        {
            if (source == null || !AssetDatabase.IsOpenForEdit(source)) return "This character asset is unavailable for editing.";
            if (source == _draft?.SourceCharacter && (!_draft.IsDirectSession || _kitSourceArtDirty ||
                StudioDraftRepository.Revision(_draft.DocumentJson, _draft.LibraryJson) != _draft.SavedRevision))
                return "Save the open character kit before editing its stats here.";
            return null;
        }

        private static StatBlock ReadStatTableStats(CharacterObject source)
        {
            if (!source.StudioOwned) return CharacterObjectCatalogBuilder.ReadNativeBaseStats(source);
            return source.CreateStudioMetadata().BaseStats ?? throw new InvalidOperationException("The Studio metadata has no base stats.");
        }

        private void SaveStatTableEdits()
        {
            if (!CanSaveStatTable())
            {
                SetStatus("Return to Edit Mode and wait for compilation before saving stats.");
                return;
            }
            if (rootVisualElement.focusController?.focusedElement is VisualElement focused)
            {
                var cell = focused as StatTableCell ?? focused.GetFirstAncestorOfType<StatTableCell>();
                if (cell != null) CommitStatTableCell(cell, cell.text);
            }
            if (_statTableEdits.Count == 0) { SetStatus("No stat edits to save."); return; }

            var rows = _statTableEdits.GroupBy(edit => edit.Source == null ? EntityId.None : edit.Source.GetEntityId()).ToArray();
            var failures = new List<string>();
            var saved = 0;
            foreach (var group in rows)
            {
                var edits = group.ToArray();
                var source = edits[0].Source;
                try
                {
                    SaveStatTableRow(source, edits);
                    foreach (var edit in edits) _statTableEdits.Remove(edit);
                    saved += edits.Length;
                }
                catch (Exception e)
                {
                    failures.Add((source == null ? "Missing character" : source.FighterName) + " — " + e.Message);
                }
            }
            Rebuild();
            var result = "Saved " + saved + (saved == 1 ? " stat edit." : " stat edits.");
            if (failures.Count > 0) result += " Pending edits remain for " + string.Join(" | ", failures);
            SetStatus(result);
        }

        private void SaveStatTableRow(CharacterObject source, StatTableEdit[] edits)
        {
            var blocked = StatTableEditBlock(source);
            if (blocked != null) throw new InvalidOperationException(blocked);
            var current = ReadStatTableStats(source);
            foreach (var edit in edits)
            {
                var value = current.Get(edit.Stat);
                if (value != edit.Original && value != edit.Value)
                    throw new InvalidOperationException(edit.Stat + " changed since this edit. Check the current value and enter the edit again.");
            }
            if (edits.All(edit => current.Get(edit.Stat) == edit.Value)) return;

            var metadata = source.CreateStudioMetadata();
            var bundle = source.StudioBundleHash;
            if (metadata != null)
            {
                var session = StudioProductionBridge.OpenSource(source);
                try
                {
                    if (!StudioDraftRepository.TryRead(session, out var document, out var library, out var error))
                        throw new InvalidOperationException(error);
                    var stats = StudioDocumentService.BeginKitEditing(document).BaseStats;
                    foreach (var edit in edits) stats.Set(edit.Stat, edit.Value);
                    var compiled = StudioCompiler.Compile(document, library);
                    if (!compiled.Success) throw new InvalidOperationException(compiled.Diagnostics.First().ToString());
                    metadata.BaseStats = compiled.Character.BaseStats;
                    bundle = compiled.Hashes.Bundle;
                }
                finally { DestroyImmediate(session); }
            }

            Undo.IncrementCurrentGroup();
            var group = Undo.GetCurrentGroup();
            const string action = "Save character stats";
            Undo.SetCurrentGroupName(action);
            var active = source == _draft?.SourceCharacter;
            Undo.RegisterCompleteObjectUndo(active ? new UnityEngine.Object[] { source, _draft } : new UnityEngine.Object[] { source }, action);
            StudioDraftAsset refreshed = null;
            try
            {
                if (source.SecondaryStats == null && edits.Any(edit => StatTableColumns.Any(c => c.Stat == edit.Stat && c.Percent)))
                    source.SecondaryStats = new CharacterSecondaryStats { RecoveryRate = 100 };
                var serialized = new SerializedObject(source);
                foreach (var edit in edits)
                {
                    var stat = StatTableColumns.First(column => column.Stat == edit.Stat);
                    var property = serialized.FindProperty(stat.Property);
                    if (property == null) throw new InvalidOperationException("The asset has no " + stat.Title + " field.");
                    property.floatValue = stat.Percent ? edit.Value / 100f : edit.Value;
                }
                serialized.ApplyModifiedPropertiesWithoutUndo();
                if (metadata != null) source.SetStudioMetadata(metadata, bundle);
                if (active) refreshed = StudioProductionBridge.OpenSource(source);
                EditorUtility.SetDirty(source);
                AssetDatabase.SaveAssetIfDirty(source);

                if (refreshed != null)
                {
                    _draft.DocumentJson = refreshed.DocumentJson;
                    _draft.LibraryJson = refreshed.LibraryJson;
                    _draft.ImportedSourceHash = refreshed.ImportedSourceHash;
                    _draft.SavedRevision = refreshed.SavedRevision;
                    _kitTrackedSource = source;
                    _kitSavedSourceFingerprint = refreshed.ImportedSourceHash;
                    _kitSourceArtDirty = false;
                    ReadDraft();
                }
                Undo.CollapseUndoOperations(group);
            }
            catch
            {
                Undo.RevertAllDownToGroup(group);
                throw;
            }
            finally
            {
                if (refreshed != null) DestroyImmediate(refreshed);
                Undo.IncrementCurrentGroup();
            }
        }
    }
}
#endif
