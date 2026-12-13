using System;
using System.Collections.Generic;
using System.Linq;
using FightingAllstar.Adapters;
using FightingAllstar.Core.Content;
using FightingAllstar.Core.Run;
using FightingAllstar.Presentation.Content;
using FightingAllstar.Presentation.Economy;
using FightingAllstar.Presentation.Route;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[System.Serializable]
public class CharacterSlot
{
    public string SlotName;
    public CharacterLoadOut LoadOutPosition;
    public CharacterObject AssignedCharacter;

    public void AssignCharacter(CharacterObject character) => AssignedCharacter = character;
}

public class CharacterSelectionManager : MonoBehaviour
{
    [Header("UI References")]
    [SerializeField] private GameObject inventoryScreen;
    [SerializeField] private GridLayoutGroup gridLayoutGroup;
    [SerializeField] private GameObject characterDisplayPrefab;
    [SerializeField] private TextMeshProUGUI totalCCText;
    [SerializeField] private CharacterLoadOut currentSelectedLoadOut;

    [Header("Formation")]
    [SerializeField] private List<CharacterSlot> characterSlots;

    public static CharacterSelectionManager Instance { get; private set; }

    private bool _isInitialized;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
    }

    public void EnsureInitialized()
    {
        if (!_isInitialized)
        {
            _isInitialized = true;
            InitializeUI();
        }
    }

    private void Start()
    {
        EnsureInitialized();
    }

    private void OnEnable()
    {
        if (_isInitialized)
        {
            RestoreSavedFormation();
            UpdateTotalTeamCC();
        }
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void InitializeUI()
    {
        if (inventoryScreen != null) inventoryScreen.SetActive(false);
        if (characterSlots == null || characterSlots.Count != 4)
            Debug.LogError("Character Loadout needs four configured positions: three active slots and an optional reserve slot.", this);

        if (DungeonFlowContext.ActiveRun == null && new LocalRunStateStore().TryLoad(out var saved) &&
            (saved.Status == RunStatus.InProgress || saved.Status == RunStatus.InBattle))
        {
            DungeonFlowContext.SetCatalog(CharacterObjectCatalogBuilder.Load(null).Characters);
            DungeonFlowContext.BeginDungeonFlowForEncounter(DungeonFlowContext.GetProfileForId(saved.ProfileId), saved, null);
        }
        RestoreSavedFormation();
        if (GetComponent<FightingAllstar.Presentation.Loadout.CharacterLoadoutView>() == null) PopulateCharacterGrid();
        UpdateTotalTeamCC();

        if (DungeonFlowContext.IsDungeonLoadoutMode)
        {
            var changeSceneObj = GameObject.Find("ChangeScene");
            if (changeSceneObj != null)
            {
                var text = changeSceneObj.GetComponentInChildren<TextMeshProUGUI>();
                if (text != null) text.text = DungeonFlowContext.ActiveRun != null ? "Back to Route" : "Back to Stages";
                var btn = changeSceneObj.GetComponent<Button>();
                if (btn != null)
                {
                    btn.onClick.RemoveAllListeners();
                    btn.onClick.AddListener(OnBackButtonClicked);
                }
            }
        }
    }

    public int GetSlotIndex(CharacterLoadOut loadOut)
    {
        if (characterSlots == null || loadOut == null) return -1;
        return characterSlots.FindIndex(slot => slot != null && slot.LoadOutPosition == loadOut);
    }

    public CharacterObject GetAssignedCharacter(CharacterLoadOut loadOut)
    {
        EnsureInitialized();
        if (characterSlots == null || loadOut == null) return null;
        var slot = characterSlots.FirstOrDefault(s => s != null && s.LoadOutPosition == loadOut);
        return slot?.AssignedCharacter;
    }

    public CharacterSlot GetSlot(int index)
    {
        if (characterSlots == null || index < 0 || index >= characterSlots.Count) return null;
        return characterSlots[index];
    }

    public string TeamStatus => totalCCText == null ? string.Empty : totalCCText.text;

    public bool TryAssignToSlot(int index, CharacterObject character, out string error)
    {
        error = null;
        var slot = GetSlot(index);
        if (slot?.LoadOutPosition == null) { error = "Choose a valid formation position."; return false; }
        if (character != null && !CanAssign(character, out error)) return false;
        var formation = characterSlots.Select(s => s?.AssignedCharacter).ToList();
        AssignWithSwap(formation, index, character);
        if (!DungeonFlowContext.HasUniqueFormationCharacters(formation))
        { error = TeamIdentityRules.FamilyConflictMessage; return false; }

        ApplySelectedCharacters(formation);
        return true;
    }

    public int ApplySuggestedFormation(IReadOnlyList<string> recommendedSlots, out string error)
    {
        error = null;
        var inventory = PlayerInventoryService.Instance;
        if (inventory == null || characterSlots == null) return 0;

        var formation = characterSlots.Select(s => s?.AssignedCharacter).ToList();
        var applied = 0;
        for (var i = 0; i < formation.Count && i < recommendedSlots.Count; i++)
        {
            if (characterSlots[i]?.LoadOutPosition == null || string.IsNullOrEmpty(recommendedSlots[i])) continue;
            var character = inventory.FindDefinition(recommendedSlots[i]);
            if (character == null || !CanAssign(character, out _)) continue;
            AssignWithSwap(formation, i, character);
            applied++;
        }
        if (!DungeonFlowContext.HasUniqueFormationCharacters(formation))
        { error = TeamIdentityRules.FamilyConflictMessage; return 0; }
        if (applied > 0) ApplySelectedCharacters(formation);
        return applied;
    }

    private static bool CanAssign(CharacterObject character, out string error)
    {
        error = null;
        if (DungeonFlowContext.UsesSessionRoster)
        {
            if (DungeonFlowContext.FindRunFighter(character.DefinitionId)?.DefinitionSnapshot == null)
            { error = "Choose a fighter from this dungeon's session roster."; return false; }
            if (DungeonFlowContext.IsCharacterDefeated(character))
            { error = "This fighter is defeated and unavailable for this run."; return false; }
            return true;
        }
        if (!character.RuntimeReady || PlayerInventoryService.Instance?.FindOwnedByDefinition(character.DefinitionId) == null)
        { error = "Choose an owned, battle-ready fighter."; return false; }
        if (!DungeonFlowContext.IsCharacterEligible(DungeonFlowContext.ActiveProfile, character))
        { error = "This fighter does not meet the dungeon policy."; return false; }
        if (DungeonFlowContext.IsCharacterDefeated(character))
        { error = "This fighter is defeated and unavailable for this run."; return false; }
        return true;
    }

    private static void AssignWithSwap(List<CharacterObject> formation, int targetIndex, CharacterObject character)
    {
        var sourceIndex = character == null ? -1 : formation.FindIndex(c => c != null && c.DefinitionId == character.DefinitionId);
        if (sourceIndex >= 0 && sourceIndex != targetIndex) formation[sourceIndex] = formation[targetIndex];
        formation[targetIndex] = character;
    }

    private void ApplySelectedCharacters(List<CharacterObject> formation)
    {
        var inventory = PlayerInventoryService.Instance;
        if (inventory == null) return;
        ApplyFormationToSlots(formation.Select(character => FormationFighterId(character, inventory)).ToList(), inventory);
        UpdateTotalTeamCC();
        CloseInventory();
    }

    public void SwapFormationPositions(int first, int second)
    {
        SwapSlots(GetSlot(first)?.LoadOutPosition, GetSlot(second)?.LoadOutPosition);
    }

    private void RestoreSavedFormation()
    {
        if (characterSlots == null) return;
        var inventory = PlayerInventoryService.Instance;
        if (inventory == null) return;

        var profile = DungeonFlowContext.IsDungeonLoadoutMode ? DungeonFlowContext.ActiveProfile : null;
        var run = DungeonFlowContext.ActiveRun;
        if (DungeonFlowContext.UsesSessionRoster)
        {
            ApplyFormationToSlots(run.Formation, inventory);
            return;
        }
        var definitions = inventory.GetOwnedDefinitions();

        var candidateInstanceIds = new List<string>(new string[characterSlots.Count]);
        for (var i = 0; i < candidateInstanceIds.Count; i++) candidateInstanceIds[i] = string.Empty;

        // 1. If in Dungeon Flow with an Active Run, check run formation or run roster
        if (run != null)
        {
            if (run.Formation != null && run.Formation.Count == 4)
            {
                for (var i = 0; i < characterSlots.Count && i < run.Formation.Count; i++)
                {
                    candidateInstanceIds[i] = run.Formation[i] ?? string.Empty;
                }
            }
            else if (run.Roster != null && run.Roster.Count > 0)
            {
                for (var i = 0; i < run.Roster.Count; i++)
                {
                    var rf = run.Roster[i];
                    if (rf == null || rf.IsDefeated || rf.CurrentHealth <= 0) continue;
                    var slot = (rf.OriginalFormationIndex >= 0 && rf.OriginalFormationIndex < characterSlots.Count)
                        ? rf.OriginalFormationIndex
                        : i;
                    if (slot >= 0 && slot < characterSlots.Count && string.IsNullOrEmpty(candidateInstanceIds[slot]))
                    {
                        var owned = inventory.FindOwnedByDefinition(rf.DefinitionId);
                        if (owned != null) candidateInstanceIds[slot] = owned.instanceId;
                    }
                }
            }
        }

        // 2. If in Dungeon Mode and still empty, check profile dungeon formation
        if (run == null && profile != null && !candidateInstanceIds.Any(id => !string.IsNullOrEmpty(id)))
        {
            var dungeonFormation = inventory.GetDungeonFormation(profile.Id);
            if (dungeonFormation != null && dungeonFormation.Count == characterSlots.Count && dungeonFormation.Any(id => !string.IsNullOrEmpty(id)))
            {
                for (var i = 0; i < characterSlots.Count; i++)
                {
                    candidateInstanceIds[i] = dungeonFormation[i] ?? string.Empty;
                }
            }
        }

        // 3. If still empty, check PlayerInventoryService snapshot formation
        if (run == null && !candidateInstanceIds.Any(id => !string.IsNullOrEmpty(id)))
        {
            var savedFormation = inventory.Snapshot?.formation;
            if (savedFormation != null && savedFormation.Any(id => !string.IsNullOrEmpty(id)))
            {
                for (var i = 0; i < characterSlots.Count && i < savedFormation.Count; i++)
                {
                    candidateInstanceIds[i] = savedFormation[i] ?? string.Empty;
                }
            }
        }

        // 4. If still empty, check LocalEconomyStore
        if (run == null && !candidateInstanceIds.Any(id => !string.IsNullOrEmpty(id)))
        {
            try
            {
                var store = new LocalEconomyStore();
                var state = store.LoadOrCreateLocalProfile();
                if (state != null && state.FormationDefinitionIds != null && state.FormationDefinitionIds.Count == characterSlots.Count)
                {
                    var instIds = inventory.GetInstanceFormation(state.FormationDefinitionIds);
                    if (instIds != null && instIds.Any(id => !string.IsNullOrEmpty(id)))
                    {
                        for (var i = 0; i < characterSlots.Count; i++)
                        {
                            candidateInstanceIds[i] = instIds[i] ?? string.Empty;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("Could not load local economy formation: " + ex.Message, this);
            }
        }

        // 5. If still empty, check if characterSlots already have AssignedCharacter pre-configured
        if (run == null && !candidateInstanceIds.Any(id => !string.IsNullOrEmpty(id)))
        {
            for (var i = 0; i < characterSlots.Count; i++)
            {
                var assigned = characterSlots[i]?.AssignedCharacter;
                if (assigned != null)
                {
                    var owned = inventory.FindOwnedByDefinition(assigned.DefinitionId);
                    if (owned != null)
                    {
                        candidateInstanceIds[i] = owned.instanceId;
                    }
                }
            }
        }

        // 6. If STILL empty, auto-fill slots with eligible owned characters
        if (run == null && !candidateInstanceIds.Any(id => !string.IsNullOrEmpty(id)))
        {
            var eligible = definitions.Where(d => d != null && (profile == null || DungeonFlowContext.IsCharacterEligible(profile, d))).ToList();
            var used = new HashSet<(bool HasFamily, string Id)>();
            var slot = 0;
            foreach (var character in eligible)
            {
                if (slot == characterSlots.Count) break;
                var owned = inventory.FindOwnedByDefinition(character.DefinitionId);
                if (owned != null && used.Add(TeamIdentityRules.Identity(character.DefinitionId, character.FamilyId)))
                    candidateInstanceIds[slot++] = owned.instanceId;
            }
        }

        // Filter against profile eligibility if in dungeon mode, and prevent duplicates
        var usedInstances = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < candidateInstanceIds.Count; i++)
        {
            var instId = candidateInstanceIds[i];
            if (string.IsNullOrEmpty(instId) || !usedInstances.Add(instId))
            {
                candidateInstanceIds[i] = string.Empty;
                continue;
            }

            var owned = inventory.FindOwnedByInstance(instId);
            if (owned == null)
            {
                candidateInstanceIds[i] = string.Empty;
                continue;
            }

            var def = definitions.FirstOrDefault(c => c != null && c.DefinitionId == owned.definitionId);
            if (def == null || DungeonFlowContext.IsCharacterDefeated(def) || (profile != null && !DungeonFlowContext.IsCharacterEligible(profile, def)))
            {
                candidateInstanceIds[i] = string.Empty;
            }
        }

        ApplyFormationToSlots(candidateInstanceIds, inventory);
    }

    private void ApplyFormationToSlots(IReadOnlyList<string> formation, PlayerInventoryService inventory)
    {
        if (characterSlots == null || formation == null || inventory == null) return;
        var session = DungeonFlowContext.UsesSessionRoster ? DungeonFlowContext.ActiveRun : null;
        var identities = new HashSet<(bool HasFamily, string Id)>();
        for (var i = 0; i < characterSlots.Count; i++)
        {
            var slot = characterSlots[i];
            if (slot == null || slot.LoadOutPosition == null) continue;
            var ownedId = i < formation.Count ? formation[i] : string.Empty;
            var owned = session == null && !string.IsNullOrEmpty(ownedId) ? inventory.FindOwnedByInstance(ownedId) : null;
            var fighter = session?.FindFighter(ownedId);
            var definitionId = fighter?.DefinitionId ?? owned?.definitionId;
            var character = definitionId == null ? null : inventory.FindDefinition(definitionId);
            if (fighter != null && (fighter.IsDefeated || fighter.CurrentHealth <= 0)) character = null;
            if (character != null && !identities.Add(TeamIdentityRules.Identity(character.DefinitionId, character.FamilyId)))
            { character = null; owned = null; }
            slot.AssignCharacter(character);
            slot.LoadOutPosition.DisplayCharacterInfo(character, owned);
        }
    }

    private static string FormationFighterId(CharacterObject character, PlayerInventoryService inventory)
    {
        if (character == null) return string.Empty;
        return (DungeonFlowContext.UsesSessionRoster ? DungeonFlowContext.FindRunFighter(character.DefinitionId)?.RunFighterId :
            inventory.FindOwnedByDefinition(character.DefinitionId)?.instanceId) ?? string.Empty;
    }

    public IEnumerable<CharacterObject> LoadoutRoster()
    {
        var inventory = PlayerInventoryService.Instance;
        if (inventory == null) return Enumerable.Empty<CharacterObject>();
        if (DungeonFlowContext.UsesSessionRoster)
            return DungeonFlowContext.ActiveRun.Roster.Select(f => inventory.FindDefinition(f.DefinitionId)).Where(c => c != null);
        return inventory.GetOwnedDefinitions().Where(c => c != null &&
            DungeonFlowContext.IsCharacterEligible(DungeonFlowContext.ActiveProfile, c));
    }

    private void PopulateCharacterGrid()
    {
        if (gridLayoutGroup == null || characterDisplayPrefab == null)
        {
            Debug.LogError("Character grid or character card prefab is not assigned in the loadout scene.", this);
            return;
        }

        for (var i = gridLayoutGroup.transform.childCount - 1; i >= 0; i--)
            Destroy(gridLayoutGroup.transform.GetChild(i).gameObject);

        var inventory = PlayerInventoryService.Instance;
        if (inventory == null)
        {
            Debug.LogError("Player inventory is unavailable; cannot populate the owned roster.", this);
            return;
        }

        // Add "Empty This Slot" command as the first item in the grid
        var emptyCardObj = Instantiate(characterDisplayPrefab, gridLayoutGroup.transform);
        var emptyCard = emptyCardObj.GetComponent<GachaChar>();
        if (emptyCard != null)
        {
            emptyCard.SetAsEmptySlotCommand();
        }

        foreach (var character in LoadoutRoster().OrderBy(DungeonFlowContext.IsCharacterDefeated))
        {
            var card = Instantiate(characterDisplayPrefab, gridLayoutGroup.transform);
            var characterCard = card.GetComponent<GachaChar>();
            if (characterCard == null)
            {
                Debug.LogError("Character card prefab is missing its GachaChar component.", card);
                Destroy(card);
                continue;
            }
            characterCard.SetCharacter(character);
            if (DungeonFlowContext.IsCharacterDefeated(character))
            {
                var overlay = new GameObject("Defeated overlay", typeof(RectTransform), typeof(Image));
                overlay.transform.SetParent(card.transform, false);
                var rect = (RectTransform)overlay.transform;
                rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
                overlay.GetComponent<Image>().color = new Color(0, 0, 0, .75f);
                var cross = new GameObject("Defeated cross", typeof(RectTransform), typeof(TextMeshProUGUI));
                cross.transform.SetParent(overlay.transform, false);
                var crossRect = (RectTransform)cross.transform;
                crossRect.anchorMin = Vector2.zero; crossRect.anchorMax = Vector2.one; crossRect.offsetMin = crossRect.offsetMax = Vector2.zero;
                var label = cross.GetComponent<TextMeshProUGUI>(); label.text = "×"; label.fontSize = 72;
                label.alignment = TextAlignmentOptions.Center; label.color = Color.white; label.raycastTarget = false;
                var button = card.GetComponent<Button>(); if (button != null) button.interactable = false;
            }
        }
    }

    public void SelectCharacterLoadOut(CharacterLoadOut selectedLoadOut)
    {
        if (selectedLoadOut == null || characterSlots == null ||
            !characterSlots.Any(slot => slot != null && slot.LoadOutPosition == selectedLoadOut)) return;

        currentSelectedLoadOut = selectedLoadOut;
        foreach (var slot in characterSlots)
            slot?.LoadOutPosition?.ToggleSelectionVisual(slot.LoadOutPosition == selectedLoadOut);

        if (inventoryScreen == null) return;
        inventoryScreen.SetActive(true);
        FightingAllstar.Presentation.ScreenMotion.Enter(inventoryScreen.transform as RectTransform);
        var scrollRect = inventoryScreen.GetComponent<ScrollRect>();
        if (scrollRect != null) scrollRect.verticalNormalizedPosition = 1f;
    }

    public void AssignCharacterToLoadOut(CharacterObject character)
    {
        if (!TryAssignToSlot(GetSlotIndex(currentSelectedLoadOut), character, out var error))
        {
            if (totalCCText != null) totalCCText.text = error;
            Debug.LogWarning(error, this);
        }
    }

    public void SwapSlots(CharacterLoadOut slotA, CharacterLoadOut slotB)
    {
        if (slotA == null || slotB == null || slotA == slotB || characterSlots == null) return;
        var indexA = characterSlots.FindIndex(s => s != null && s.LoadOutPosition == slotA);
        var indexB = characterSlots.FindIndex(s => s != null && s.LoadOutPosition == slotB);
        if (indexA < 0 || indexB < 0) return;

        var inventory = PlayerInventoryService.Instance;
        if (inventory == null) return;

        var formation = new List<string>(4);
        for (var i = 0; i < 4; i++)
        {
            var assigned = characterSlots[i]?.AssignedCharacter;
            formation.Add(FormationFighterId(assigned, inventory));
        }

        var temp = formation[indexA];
        formation[indexA] = formation[indexB];
        formation[indexB] = temp;

        ApplyFormationToSlots(formation, inventory);
        UpdateTotalTeamCC();
    }

    public void ClearCurrentSelectedSlot()
    {
        if (characterSlots == null || currentSelectedLoadOut == null) return;
        var slotIndex = characterSlots.FindIndex(slot => slot != null && slot.LoadOutPosition == currentSelectedLoadOut);
        if (slotIndex < 0 || PlayerInventoryService.Instance == null) return;

        var inventory = PlayerInventoryService.Instance;
        var formation = new List<string>(4);
        for (var i = 0; i < 4; i++)
        {
            var assigned = characterSlots[i]?.AssignedCharacter;
            formation.Add(FormationFighterId(assigned, inventory));
        }
        formation[slotIndex] = string.Empty;
        ApplyFormationToSlots(formation, inventory);
        UpdateTotalTeamCC();
        CloseInventory();
    }

    public void EmptyThisSlot() => ClearCurrentSelectedSlot();

    // Kept as a compatibility entry point for older scene button bindings.
    public void ClearFighterInfo() => ClearCurrentSelectedSlot();

    public void OnBackButtonClicked()
    {
        if (DungeonFlowContext.IsDungeonLoadoutMode)
        {
            if (DungeonFlowContext.ActiveRun != null)
            {
                FightingAllstar.Presentation.ScreenMotion.LoadScene("Combat");
            }
            else
            {
                DungeonFlowContext.Clear();
                FightingAllstar.Presentation.ScreenMotion.LoadScene("Combat");
            }
        }
        else
        {
            FightingAllstar.Presentation.ScreenMotion.LoadScene("MainMenu");
        }
    }

    private void CloseInventory()
    {
        foreach (var slot in characterSlots)
            slot?.LoadOutPosition?.ToggleSelectionVisual(false);
        if (inventoryScreen != null) FightingAllstar.Presentation.ScreenMotion.Exit(inventoryScreen.transform as RectTransform,
            () => { if (inventoryScreen != null) inventoryScreen.SetActive(false); });
        currentSelectedLoadOut = null;
    }

    private void UpdateTotalTeamCC()
    {
        SaveRunFormation();
        if (totalCCText == null || characterSlots == null) return;
        var total = characterSlots
            .Where(slot => slot?.AssignedCharacter != null)
            .Sum(slot => (long)FightingAllstar.Presentation.Loadout.LoadoutStats.Resolve(slot.AssignedCharacter).CombatClass);

        var enemy = FightingAllstar.Presentation.Loadout.LoadoutStats.EnemyCombatClass;
        totalCCText.text = FightingAllstar.Presentation.Loadout.LoadoutStats.Comparison(total, enemy);
        totalCCText.color = total >= enemy && total > 0 ? new Color(.41f, .88f, .52f) : new Color(1f, .40f, .44f);
    }

    public void DeselectAll()
    {
        if (characterSlots == null) return;
        foreach (var slot in characterSlots)
            slot?.LoadOutPosition?.ToggleSelectionVisual(false);
    }

    private void SaveRunFormation()
    {
        var inventory = PlayerInventoryService.Instance;
        if (inventory == null || characterSlots == null || characterSlots.Count != 4) return;

        var formation = characterSlots.Select(s => FormationFighterId(s?.AssignedCharacter, inventory)).ToList();

        // 1. If in Dungeon run, persist to ActiveRun and LocalRunStateStore
        var run = DungeonFlowContext.ActiveRun;
        if (run != null)
        {
            run.Formation = new List<string>(formation);
            new LocalRunStateStore().Save(run);
            return;
        }

        // 2. If in Dungeon mode with profile, persist dungeon formation
        if (DungeonFlowContext.IsDungeonLoadoutMode && DungeonFlowContext.ActiveProfile != null)
        {
            inventory.SaveDungeonFormation(DungeonFlowContext.ActiveProfile.Id, formation);
        }

        // 3. Persist standard account formation to inventory snapshot and LocalEconomyStore
        if (inventory.Snapshot != null)
        {
            while (inventory.Snapshot.formation.Count < 4) inventory.Snapshot.formation.Add(string.Empty);
            for (var i = 0; i < 4; i++)
            {
                inventory.Snapshot.formation[i] = formation[i];
            }
        }

        try
        {
            var defIds = inventory.GetDefinitionFormation(formation);
            var store = new LocalEconomyStore();
            if (store.TryLoad(out var state))
            {
                state.FormationDefinitionIds = defIds;
                store.Save(state);
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning("Failed saving formation to LocalEconomyStore: " + ex.Message, this);
        }
    }

    public void OnPlayButtonClicked()
    {
        SaveRunFormation();
        var inventory = PlayerInventoryService.Instance;
        var run = DungeonFlowContext.ActiveRun;
        if (run == null) { FightingAllstar.Presentation.ScreenMotion.LoadScene("Combat"); return; }
        if (inventory == null || characterSlots == null || characterSlots.Count != 4) return;
        try
        {
            var characters = characterSlots.Select(s => s?.AssignedCharacter).ToList();
            string error;
            if (!DungeonFlowContext.UsesSessionRoster &&
                !DungeonFlowContext.ValidateFormation(DungeonFlowContext.ActiveProfile, characters, out error))
                throw new InvalidOperationException(error);
            var selected = new List<RunFighterSeed>();
            for (var slot = 0; slot < 4; slot++)
            {
                var character = characters[slot];
                if (character == null) continue;
                if (DungeonFlowContext.UsesSessionRoster)
                {
                    var fighter = DungeonFlowContext.FindRunFighter(character.DefinitionId);
                    if (fighter == null) throw new InvalidOperationException("Choose a fighter from this dungeon's session roster.");
                    selected.Add(new RunFighterSeed { OwnedFighterId = fighter.RunFighterId,
                        Definition = new CharacterDefinition { Id = fighter.DefinitionId }, FormationSlot = slot, IsReserve = slot == 3 });
                    continue;
                }
                var owned = inventory.FindOwnedByDefinition(character.DefinitionId);
                var definition = DungeonFlowContext.Catalog.Find(c => c.Id == character.DefinitionId && c.RuntimeReady);
                if (owned == null || definition == null) throw new InvalidOperationException("Choose an owned, battle-ready fighter.");
                selected.Add(inventory.CreateRunFighterSeed(definition, slot));
            }
            if (!DungeonRunEngine.TrySetFormation(run, selected, DungeonFlowContext.Catalog, DungeonFlowContext.ActiveProfile,
                run.Revision, run.RunId + ":formation:" + run.Revision, out var candidate, out error))
                throw new InvalidOperationException(error);
            if (!DungeonRunEngine.TryBuildEncounter(candidate, DungeonFlowContext.Catalog, out var encounter, out error))
                throw new InvalidOperationException(error);
            new LocalRunStateStore().Save(candidate);
            DungeonFlowContext.BeginDungeonFlowForEncounter(DungeonFlowContext.ActiveProfile, candidate, encounter);
            LocalEncounterContext.Begin(encounter);
            FightingAllstar.Presentation.ScreenMotion.LoadScene(DungeonBattleScene.ForProfile(DungeonFlowContext.ActiveProfile));
        }
        catch (Exception ex)
        {
            if (totalCCText != null) totalCCText.text = ex.Message;
            Debug.LogWarning(ex.Message, this);
        }
    }
}
