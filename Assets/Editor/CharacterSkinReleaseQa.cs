using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Local;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Profiles;
using UnityEditor;
using UnityEngine;

public static class CharacterSkinReleaseQa
{
    sealed class Preferences:ICharacterSkinPreferences
    {
        public readonly Dictionary<string,string> Values=new Dictionary<string,string>();
        public int Writes;
        public string Read(string key)=>Values.TryGetValue(key,out var value)?value:"";
        public void Write(string key,string value){Values[key]=value;Writes++;}
    }
    sealed class Owner:ICharacterSkinOwnership
    {
        public string ProfileId{get;set;}
        public readonly HashSet<string> Characters=new HashSet<string>(),Entitlements=new HashSet<string>();
        public bool OwnsCharacter(string id)=>Characters.Contains(id);
        public bool OwnsEntitlement(string id)=>Entitlements.Contains(id);
    }
    static void Require(bool condition,string label){if(!condition)throw new InvalidOperationException("Character skin QA: "+label);}

    [MenuItem("Monster Pouch/QA/Character skins CODE 2026-12-10")]
    public static void VerifyCode()
    {
        var ids=new[]{"pombu-dragon","bugrum-santa-claus","floru-christmas-tree","brol-decorated","wudo-nutcracker"};
        Require(CharacterSkinCatalog.All.Select(s=>s.Id).SequenceEqual(ids),"exact five skins");
        Require(CharacterSkinCatalog.All.Select(s=>s.CharacterId).SequenceEqual(new[]{"popow","bugaloo","flo","arboreo","kayon"}),"real identities");
        Require(CharacterSkinCatalog.All.Select(s=>s.DisplaySaturnkensPrice).SequenceEqual(new long[]{60,40,40,40,60}),"Pombu/Wudo 60; other skins 40 Saturnkens");
        Require(GuestProgressionCatalogue.FinalTrophies==1800,"report changed final trophy policy before release");
        Require(CharacterSkinCatalog.All.Count(s=>s.RequiresFinalTrophyMilestone)==1&&CharacterSkinCatalog.Find("pombu-dragon").RequiresFinalTrophyMilestone,"Pombu-only trophy policy");
        var preferences=new Preferences();var owner=new Owner{ProfileId="qa-a"};var selection=new CharacterSkinSelection(owner,preferences);
        foreach(var skin in CharacterSkinCatalog.All)
        {
            Require(skin.Entitlement=="skin:"+skin.Id,"stable entitlement");
            Require(!selection.TrySelect(skin.CharacterId,skin.Id),"no implicit ownership");
            owner.Characters.Add(skin.CharacterId);
            Require(!selection.TrySelect(skin.CharacterId,skin.Id),"character ownership is not cosmetic ownership");
            owner.Entitlements.Add(skin.Entitlement);
            Require(selection.TrySelect(skin.CharacterId,skin.Id)&&selection.Selected(skin.CharacterId)==skin,"equip owned skin");
            Require(new CharacterSkinSelection(owner,preferences).Selected(skin.CharacterId)==skin,"selection survives recreation");
            int writes=preferences.Writes;Require(selection.TrySelect(skin.CharacterId,skin.Id)&&preferences.Writes==writes,"idempotent selection");
            owner.Entitlements.Remove(skin.Entitlement);Require(selection.Selected(skin.CharacterId)==null,"revocation immediately falls back");
            owner.Entitlements.Add(skin.Entitlement);owner.Characters.Remove(skin.CharacterId);
            Require(selection.Selected(skin.CharacterId)==null,"revoked character also falls back");owner.Characters.Add(skin.CharacterId);
        }
        Require(!selection.TrySelect("flo","pombu-dragon"),"cross-character rejected");
        Require(!selection.TrySelect("flo","../../skin"),"unknown cosmetic rejected");
        Require(!selection.TrySelect("../../character",""),"unknown base character rejected");
        Require(selection.TrySelect("flo","")&&selection.Selected("flo")==null,"restore base");
        var roster=EconomyCharacterCatalog.Worlds.SelectMany(w=>w.CharacterIds).ToArray();
        Require(roster.Length==44&&roster.All(CharacterSkinSelection.KnownCharacter),"all44 base appearances");
        foreach(string id in roster)
        {
            owner.Characters.Add(id);Require(CharacterSkinSelection.PreferenceKey(owner.ProfileId,id).EndsWith("."+id,StringComparison.Ordinal),"stable known base key");
            if(CharacterSkinCatalog.ForCharacter(id)!=null)continue;
            int writes=preferences.Writes;
            Require(selection.TrySelect(id,"")&&selection.Selected(id)==null&&preferences.Writes==writes,"base-only character creates no empty preference");
            Require(!selection.TrySelect(id,ids[0]),"base-only cannot inherit another character skin");
        }
        var second=new Owner{ProfileId="qa-b"};
        foreach(var s in CharacterSkinCatalog.All){second.Characters.Add(s.CharacterId);second.Entitlements.Add(s.Entitlement);}
        Require(new CharacterSkinSelection(second,preferences).Selected("popow")==null,"profiles isolated");
        preferences.Write(CharacterSkinSelection.PreferenceKey(owner.ProfileId,"flo"),"pombu-dragon");
        Require(selection.Selected("flo")==null,"tampered stored preference rejected");
        Require(new CharacterSkinSelection(null,preferences).Selected("popow")==null,"missing owner no skin");
        Require(!new CharacterSkinSelection(null,preferences).TrySelect("popow",""),"missing owner cannot save selection");
        foreach(float width in new[]{320f,502f})
            Require(LocalGameUI.CharacterSkinRackHeight(width)>=250&&LocalGameUI.CharacterSkinRackHeight(width)<=300,
                "gallery card height remains bounded");
        Require(LocalGameUI.CharacterSkinGalleryContentHeight(508,2)>682,"variant gallery provides vertical content");
        Require(LocalGameUI.CharacterSkinGalleryContentHeight(508,2)>LocalGameUI.CharacterSkinGalleryContentHeight(508,1),"base-only gallery has no empty variant row");
        Debug.Log("Character skins CODE QA PASS. No artwork, commerce, runtime motion or Android claim.");
    }

    [MenuItem("Monster Pouch/QA/Character skins ART 2026-12-10")]
    public static void Verify()
    {
        VerifyCode();
        foreach(var skin in CharacterSkinCatalog.All)
        {
            Require(CharacterSkinArtwork.Complete(skin),"complete8x8 poses and icon/preview: "+skin.Id);
            var sprites=Resources.LoadAll<Sprite>(skin.ResourceRoot+"atlas");
            Require(sprites.Length==64&&sprites.Select(s=>s.name).Distinct().Count()==64,"64 unique imported poses");
            foreach(var sprite in sprites)
            {
                Require(sprite.texture.filterMode==FilterMode.Bilinear,"smooth texture filter");
                Require(sprite.rect.x>=0&&sprite.rect.y>=0&&sprite.rect.xMax<=sprite.texture.width&&sprite.rect.yMax<=sprite.texture.height,"atlas bounds");
                Require(sprite.pivot.x>=0&&sprite.pivot.x<=sprite.rect.width&&sprite.pivot.y>=0&&sprite.pivot.y<=sprite.rect.height,"foot anchor bounds");
            }
            Require(CharacterSkinEffects.Death(skin)!=null&&CharacterSkinEffects.Defeat(skin)!=null,"separate death/defeat assets");
            var character=CharacterUiArtwork.GetCharacter(skin.CharacterId);Require(character!=null&&character.Id==skin.CharacterId,"character identity");
            var source=character.Visuals;string before=JsonUtility.ToJson(source);var variant=CharacterSkinArtwork.Resolve(source,skin);
            Require(!ReferenceEquals(source,variant)&&JsonUtility.ToJson(source)==before,"source asset immutable");
            Require(variant.Id==source.Id&&variant.WorldWidth==source.WorldWidth&&variant.DisplayScale==source.DisplayScale&&
                variant.LobbySizePercent==source.LobbySizePercent&&variant.BriefSizePercent==source.BriefSizePercent&&variant.ShelfSizePercent==source.ShelfSizePercent&&
                variant.InGameSizePercent==source.InGameSizePercent,"designer sizes retained");
            var animation=CharacterSkinArtwork.Animations(character.Animations,skin);
            if(character.Animations?.Main!=null)Require(animation.Main.VisualDuration==character.Animations.Main.VisualDuration&&animation.Main.PlaybackSpeed==character.Animations.Main.PlaybackSpeed,"timing retained");
        }
        for(int d=0;d<8;d++)
        {
            Require(CharacterSkinEffects.DragonDash((UnitFacing)d,0)!=null&&CharacterSkinEffects.DragonDash((UnitFacing)d,.3f)!=null,"two-phase dragon facing");
            foreach(string pose in new[]{"idle","breath","attack","down"})
                Require(CharacterSkinArtwork.SummonPose(CharacterSkinCatalog.Find("wudo-nutcracker"),(UnitFacing)d,pose)!=null,"nutcracker summon8x4");
        }
        foreach(var skin in CharacterSkinCatalog.All.Where(s=>s.CharacterId=="flo"||s.CharacterId=="arboreo"||s.CharacterId=="kayon"))
            Require(CharacterSkinEffects.Prop(skin,0)!=null&&CharacterSkinEffects.Prop(skin,1)!=null,"animated cosmetic summon");
        Debug.Log("Character skins imported ART QA PASS. Visual movement, Android and publication remain separate checks.");
    }
}
