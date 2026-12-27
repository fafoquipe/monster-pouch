#if UNITY_EDITOR
using System;
using System.Linq;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Local;
using UnityEditor;
using UnityEngine;

// Explicit integration only: no InitializeOnLoad, import, SaveAssets, gameplay or GUID changes.
public static class ProjectileCoverageRegistration
{
    public static void RegisterMissing()
    {
        var config=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig");
        if(config==null)throw new InvalidOperationException("Import MatchConfig before registration.");
        var water=Resources.LoadAll<Sprite>("MonsterPouch/Eronya/Aquarion/VFX/drayven-water-v3")
            .Where(s=>s.name.StartsWith("drayven-flight-",StringComparison.Ordinal)).OrderBy(s=>s.name).ToArray();
        var rose=Resources.Load<ProjectileArtCatalog>("MonsterPouch/ProjectileArt")?.Get("rosie")?.Flight;
        var fish=Resources.LoadAll<Sprite>("MonsterPouch/Suki/suki-fish").Take(1).ToArray();
        var flower=Resources.LoadAll<Sprite>("MonsterPouch/Effects/Floral/flo-healing-bloom-v1").Take(1).ToArray();
        var note=AireolaFlightRendering.Resolve(AireolaFlightRendering.Note)?.Flight;
        // Validate the whole operation before editing any asset.
        if(water.Length!=4||rose==null||rose.Length==0||fish.Length!=1||flower.Length!=1||note==null||note.Length!=4)
            throw new InvalidOperationException("Import the existing water, rose, fish, flower and note sprites first.");
        foreach(string id in new[]{"drayven","rosie","antidota","suki","flo","alboguera","tokoro"})
            if(config.Characters.SingleOrDefault(c=>c!=null&&c.Id==id)?.Ability==null)
                throw new InvalidOperationException("Missing ability owner: "+id);
        var cone=config.Characters.Single(c=>c.Id=="tokoro");
        if(cone.Upgrades?.Length!=3||cone.Upgrades[2]==null||cone.Upgrades[2].Definition.EffectId!="tokoro-ice-cream")
            throw new InvalidOperationException("Toronko's current third Trick must own the cones.");
        CharacterDefinition Character(string id)=>config.Characters.Single(c=>c.Id==id);
        Ensure(Character("drayven").Ability,"drayven-water","Water projectile","Bola de agua",water);
        Ensure(Character("rosie").Ability,"healing-rose","Healing rose","Rosa curativa",rose);
        Ensure(Character("antidota").Ability,"healing-rose","Healing petal","Pétalo curativo",rose);
        Ensure(Character("suki").Ability,"fish","Shield fish","Pez de escudo",fish);
        Ensure(Character("flo").Ability,"planting-flower","Planting flower","Flor al plantar",flower);
        Ensure(Character("alboguera").Ability,"aireola-note","Large note","Nota grande",note);
        MoveConeSlot(cone);
        Debug.Log("Projectile controls registered without changing gameplay or saving assets. Review and save the listed ability assets.");
    }

    static void Ensure(CharacterAbility owner,string renderer,string english,string spanish,Sprite[] frames)
    {
        if(owner.ProjectileVisuals?.Any(s=>s?.VariantId=="flight")==true)return;
        MonsterPouchProjectileVisualRegistration.Register(owner,"flight",english,spanish,frames,
            noteEnglish: "Original flight appearance is retained until custom size is enabled.",
            noteSpanish: "El vuelo conserva su aspecto original hasta activar el tamaño personalizado.",rendererId:renderer);
    }

    public static void MoveConeSlot(CharacterDefinition character)
    {
        var oldOwner=character.Upgrades[1];var owner=character.Upgrades[2];
        var old=oldOwner?.ProjectileVisuals?.FirstOrDefault(s=>s?.VariantId=="flight"&&s.RendererId=="cone");
        if(owner.ProjectileVisuals?.Any(s=>s?.VariantId=="flight")==true)
        {
            // Never discard a separate human calibration silently.
            if(old!=null)Debug.LogWarning("Both Toronko Tricks contain a flight slot. Trick 3 is authoritative; compare and retire the old slot manually.");
            return;
        }
        if(old==null){Ensure(owner,"cone","Thrown ice cream","Helado arrojado",Array.Empty<Sprite>());return;}
        Undo.RecordObjects(new UnityEngine.Object[]{oldOwner,owner},"Move cone appearance to Trick 3");
        owner.ProjectileVisuals=(owner.ProjectileVisuals??Array.Empty<ProjectileVisualSlot>()).Concat(new[]{old}).ToArray();
        oldOwner.ProjectileVisuals=oldOwner.ProjectileVisuals.Where(s=>!ReferenceEquals(s,old)).ToArray();
        EditorUtility.SetDirty(oldOwner);EditorUtility.SetDirty(owner);
    }
}
#endif
