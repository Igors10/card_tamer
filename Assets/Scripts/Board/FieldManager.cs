using FishNet.Editing;
using NUnit.Framework.Internal;
using System.Collections.Generic;
using Unity.VisualScripting;
using UnityEngine;

public class FieldManager : MonoBehaviour
{
    [Header("refs")]
    [SerializeField] ParticleSystem spawnVFX;

    [Header("prefabs")]
    [SerializeField] GameObject unitPrefab;

    [Header("unit moving")]
    [SerializeField] float moveTriggerThreshold;

    [Header("unit arrays")]
    [HideInInspector] public List<Unit> unitList = new List<Unit>();
    [HideInInspector] public bool anyUnitHighlighted;

    [Header("lane winner indication")]
    [SerializeField] float winningFieldBlend = 0.8f; // how much of the player color the winning side gets
    [SerializeField] float tiedFieldBlend = 0.35f;
    [SerializeField] Color losingFieldColor = new Color(0.8f, 0.79f, 0.78f); // washed out grey cardboard

    Field[] GetCurrentPlayerFields()
    {
        return GameManager.instance.yourTurn ? GameManager.instance.player.fields : GameManager.instance.opponent.fields;
    }

    public List<Unit> GetStunnedUnits(Player player)
    {
        List<Unit> unitsToReturn = new List<Unit>();

        for (int i = 0; i < player.fields.Length; i++)
        {
            List<Unit> fieldUnits = player.fields[i].GetFieldUnits();
            foreach (Unit unit in fieldUnits) if (unit.stunned) unitsToReturn.Add(unit);
        }

        return unitsToReturn;
    }

    /// <summary>
    /// Returns a list containing all units on board or units from a specific player
    /// </summary>
    /// <returns></returns>
    public List<Unit> GetAllUnits(bool bothplayers = true, Player player = null)
    {
        List<Unit> unitsToReturn = new List<Unit>();

        for (int i = 0; i < unitList.Count; i++)
        {
            if (bothplayers == true || unitList[i].card.player == player)
            {
                unitsToReturn.Add(unitList[i]);
            }
        }

        return unitsToReturn;
    }

    /// <summary>
    /// Making chosen spawnslot visible indicating that a card can be placed there
    /// </summary>
    /// <param name="spawnSlot"></param>
    public void EnableSpawnSlots(int spawnSlot = 1)
    {
        Field[] fields = GetCurrentPlayerFields();

        //if (!GameManager.instance.yourTurn) return;

        for (int i = 0;  i < fields.Length; i++)
        {
            fields[i].EnableSpawnSlot(spawnSlot);
        }
    }

    /// <summary>
    /// Shows fields that a creature can move to during its turn
    /// </summary>
    /// <param name="fieldStart"></param>
    /// <param name="movingRange"></param>
    public void EnableMoveSlots(Field fieldStart, int movingRange)
    {
        Field[] fields = GetCurrentPlayerFields();

        // resetting the slots
        DisableAllSlots();

        int fieldStartID = 0;

        for (int i = 0; i < fields.Length; i++) // finding the correct field in the field list
        {
            if (fieldStart == fields[i]) { fieldStartID = i; break; }
        }

        // deciding ids of first and last fields to highlight in the field array
        int firstAvailableField = (fieldStartID - movingRange < 0) ? 0 : fieldStartID - movingRange;
        int lastAvailableField = (fieldStartID + movingRange >= fields.Length) ? fields.Length - 1 : fieldStartID + movingRange;

        // highlighting and making available to move to chosen array of fields
        for (int i = firstAvailableField; i <= lastAvailableField; i++)
        {
            if(fields[i] != fieldStart) fields[i].EnableSpawnSlot(); // enables next available spawnslot if any
            fields[i].MoveHighlightField(true);
        }
    }

    /// <summary>
    /// Disabling all spawnslots on all fields
    /// </summary>
    public void DisableAllSlots()
    {
        Field[] fields = GetCurrentPlayerFields();

        for (int i = 0; i < fields.Length; i++)
        {
            fields[i].DisableAllSlots();
        }
    }

    // ================
    // VISUALS
    // ================

    public void Refresh()
    {
        // FIELD COLOR
        // ==================
        Player player = GameManager.instance.player;
        Player opponent = GameManager.instance.opponent;

        // Highlighting the winning player field in each line
        for (int i = 0; i < player.fields.Length; i++)
        {
            Field playerField = player.fields[i];
            Field opponentField = opponent.fields[i];

            // comparing power
            int playerPower = playerField.GetFieldPower();
            int opponentPower = opponentField.GetFieldPower();
            bool lineTie = playerPower == opponentPower;
            bool playerWins = playerPower > opponentPower;

            // winning side gets a strong player color, losing side is greyed out, ties are lightly tinted, empty fields stay plain
            playerField.defaultColor = GetLaneFieldColor(player.playerColor, playerPower, lineTie, playerWins);
            opponentField.defaultColor = GetLaneFieldColor(opponent.playerColor, opponentPower, lineTie, !playerWins);

            // applying colors
            playerField.RefreshFieldVisuals(true);
            opponentField.RefreshFieldVisuals(true);
        }

        RefreshAuras();
    }

    Color GetLaneFieldColor(Color playerColor, int power, bool tie, bool winning)
    {
        if (power == 0 && (tie || !winning)) return Color.white;
        if (tie) return Colors.instance.BlendColor(playerColor, tiedFieldBlend);
        return winning ? Colors.instance.BlendColor(playerColor, winningFieldBlend) : losingFieldColor;
    }

    // ================
    // AURAS
    // ================

    /// <summary>
    /// Recalculates aura bonus power for every unit on board and applies only the difference to its current power
    /// </summary>
    public void RefreshAuras()
    {
        foreach (Unit target in unitList)
        {
            if (target.stunned) continue;
            int targetLane = GetLane(target);

            int auraPower = 0;
            foreach (Unit source in unitList)
            {
                // knocked out units don't give auras
                if (source == target || source.stunned) continue;
                int sourceLane = GetLane(source);

                foreach (Ability ability in source.card.abilities)
                {
                    if (ability == null || ability.abilityData == null) continue;

                    foreach (AbilityEffect effect in ability.abilityData.effects)
                    {
                        if (effect is AuraPowerEffect aura && aura.Affects(source, sourceLane, target, targetLane)) auraPower += aura.amount;
                    }
                }
            }

            int difference = auraPower - target.card.auraPower;
            if (difference == 0) continue;

            target.card.auraPower = auraPower;
            target.card.currentPower = Mathf.Max(0, target.card.currentPower + difference);
            Animations.instance.PopAnim(target.powerValue.gameObject, 0.4f, 0.3f);
            target.PlayPowerChangeVFX(difference);
            target.RefreshUnitVisuals();
        }
    }

    /// <summary>
    /// Lane index of the unit (same as GetFieldID, without the logging)
    /// </summary>
    int GetLane(Unit unit)
    {
        Player player = GameManager.instance.player;
        Player opponent = GameManager.instance.opponent;

        for (int i = 0; i < player.fields.Length; i++)
        {
            if (player.fields[i] == unit.currentField || opponent.fields[i] == unit.currentField) return i;
        }
        return 0;
    }

    // ================
    // SPAWNING UNITS
    // ================

    /// <summary>
    /// Find all lines with empty backlines
    /// </summary>
    /// <param name="potentialFields"></param>
    /// <returns></returns>
    public List<Field> FindEmptyFields(Field[] potentialFields)
    {
        List<Field> fieldsToReturn = new List<Field>();
        for (int i = 0; i < potentialFields.Length; i++)
        {
            if (potentialFields[i].units[1] == null && potentialFields[i].roundsBlocked == 0) fieldsToReturn.Add(potentialFields[i]);
        }

        return fieldsToReturn;
    }

    /// <summary>
    /// Places a unit on a field from played card
    /// </summary>
    public void PlayCard(Card cardToPlay, Player player)
    {
        Field[] fields = GetCurrentPlayerFields();

        for (int i = 0;i < fields.Length;i++)
        {
            if (fields[i].PlayCard(cardToPlay, player))
            {
                break;
            }
        }
        
        DisableAllSlots();
    }

    [SerializeField] bool spawnStars = false; // StarsVFX on spawned units (off for now)
    public bool SpawnStars => spawnStars;

    public void SpawnUnit(Card cardToSpawn, Field fieldToSpawnOn)
    {
        // checking if field is full already
        if (fieldToSpawnOn.units[1] != null) { Debug.Log("Field: cannot spawn unit, field is already full"); return; }

        int nextEmptySlot = (fieldToSpawnOn.units[0] == null) ? 0 : 1; // chooses next availavble slot to spawn unit on
        GameObject newUnitObj = Instantiate(unitPrefab, fieldToSpawnOn.unitSlots[nextEmptySlot].transform.position, Quaternion.Euler(60f, 0f, 0f), this.gameObject.transform);
        Unit newUnit = newUnitObj.GetComponent<Unit>();
        fieldToSpawnOn.units[nextEmptySlot] = newUnit;
        newUnit.InitUnit(cardToSpawn, fieldToSpawnOn);
        newUnit.PlaySpawnAnim();

        // Plays spawning "poof" VFX (special units play their own when they land)
        if (spawnStars && !newUnit.IsSpecial) ParticleManager.instance.SpawnVFX(newUnitObj.transform.position, "StarsVFX");

        // playing soundeffect
        AudioManager.instance.PlaySFX("CardPlaySFX", 0.6f);

        // Adding the unit to one of the lists
        unitList.Add(newUnit);
    }

    /// <summary>
    /// Spawns a fighting unit at a spot in the middle of the table (not on a field)
    /// </summary>
    public Unit SpawnFightUnit(Card cardToSpawn, Vector3 position)
    {
        GameObject newUnitObj = Instantiate(unitPrefab, position, Quaternion.Euler(60f, 0f, 0f), this.gameObject.transform);
        Unit newUnit = newUnitObj.GetComponent<Unit>();
        newUnit.InitUnit(cardToSpawn, null);
        newUnit.PlaySpawnAnim();

        // Plays spawning "poof" VFX (special units play their own when they land)
        if (spawnStars && !newUnit.IsSpecial) ParticleManager.instance.SpawnVFX(newUnitObj.transform.position, "StarsVFX");
        AudioManager.instance.PlaySFX("CardPlaySFX", 0.6f);

        unitList.Add(newUnit);
        return newUnit;
    }

    public int GetUnitSlot(Unit unit)
    {
        return (unit.currentField.units[0] == unit) ? 0 : 1;
    }

    public int GetFieldID(Field field)
    {
        Player player = GameManager.instance.player;
        Player opponent = GameManager.instance.opponent;

        for (int i = 0; i < player.fields.Length; i++)
        {
            if (player.fields[i] == field || opponent.fields[i] == field) { Debug.Log("FieldManager: Requested field ID is " + i); return i; }
        }

        Debug.Log("FieldManager: field ID was not found");
        return 0;
    }

    public bool IsFieldEmpty(Field field, Unit unitExeption = null)
    {
        for (int i = 0; i < field.units.Length; i++)
        {
            // checking player's field
            if (field.units[i] != null && field.units[i] != unitExeption) return false;
        }

        return true;
    }

    /// <summary>
    /// Returns another unit from the same field as passed unit
    /// </summary>
    /// <param name="unit"></param>
    /// <returns></returns>
    public Unit GetAnotherUnit(Unit unit)
    {
        for (int i = 0; i < unit.currentField.units.Length; i++)
        {
            if (unit.currentField.units[i] != unit) return unit.currentField.units[i];
        }

        return null;
    }

    // ================
    // MOVIING UNITS
    // ================

    /// <summary>
    /// Moving a unit to the next available slot on a field (front first, back if front is taken)
    /// </summary>
    /// <param name="unit"></param>
    /// <param name="targetField"></param>
    /// <summary>
    /// When the front slot gets freed, the unit left in the back slot moves to the front, so the field doesn't count as full
    /// </summary>
    public void MoveBackUnitForward(Field field)
    {
        Unit backUnit = field.units[1];
        if (field.units[0] != null || backUnit == null || backUnit.knockedOut) return;

        MoveUnit(backUnit, field);
    }

    public void MoveUnit(Unit unit, Field targetField)
    {
        // finding the first free slot (the unit's own slot counts as free)
        int targetSlot = -1;
        for (int i = 0; i < targetField.units.Length; i++)
        {
            if (targetField.units[i] == null || targetField.units[i] == unit)
            {
                targetSlot = i;
                break;
            }
        }

        if (targetSlot < 0)
        {
            Debug.Log("FieldManager: no free slot to move " + unit.name + " to");
            return;
        }

        // play soundeffect
        AudioManager.instance.PlaySFX("UnitMoveSFX");

        // making prev unit slot empty
        unit.currentField.unitSlots[GetUnitSlot(unit)].gameObject.SetActive(false);
        unit.currentField.units[GetUnitSlot(unit)] = null;

        // moving the unit to a new field slot
        unit.SlideTo(targetField.unitSlots[targetSlot].transform.position);
        unit.currentField = targetField;
        targetField.units[targetSlot] = unit;
        targetField.unitSlots[targetSlot].gameObject.SetActive(false);

        // refreshing visuals
        Refresh();
    }

    /// <summary>
    /// Checking if player dragged unit close to any potential unit slot, returns true if unit was moved to a new slot
    /// </summary>
    /// <param name="movingUnit"></param>
    public bool CheckUnitMove(Unit movingUnit)
    {
        Field[] fields = GetCurrentPlayerFields();

        Debug.Log("FieldManager: checking if "+movingUnit.name+" is dropped on one of the unit slots");
        foreach (Field field in fields)
        {
            for (int i = 0; i < field.unitSlots.Length; i++)
            {
                if (Vector3.Distance(movingUnit.transform.position, field.unitSlots[i].transform.position) < moveTriggerThreshold 
                    && field.units[i] == null && field.unitSlots[i].gameObject.activeSelf)
                {
                    MoveUnit(movingUnit, field);
                    Debug.Log("FieldManager: " + movingUnit.name + " was dropped on one of the unit slots");

                    return true;
                }
            }
        }

        Debug.Log("FieldManager: " + movingUnit.name + " wasn't close to any of the unit slots");
        return false;
    }

    // =========================
    // Highlighting units
    // =========================

    /// <summary>
    /// Highlights all chosen units on board
    /// </summary>
    /// <param name="unitsToHighlight"></param>
    public void HighlightUnits(List<Unit> unitsToHighlight)
    {
        anyUnitHighlighted = true;

        for (int i = 0; i < unitsToHighlight.Count; i++)
        {
            unitsToHighlight[i].HighlightUnit(true);
        }
    }

    public void StopHighlightUnits()
    {
        if (anyUnitHighlighted == false) return; // stop immideately if no units are highlighted

        List<Unit> allUnits = GetAllUnits();
        for (int i = 0; i < allUnits.Count; i++)
        {
            allUnits[i].HighlightUnit(false);
        }

        anyUnitHighlighted = false;
    }
}
