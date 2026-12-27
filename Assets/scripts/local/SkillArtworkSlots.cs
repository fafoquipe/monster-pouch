using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using UnityEngine;
namespace MonsterPouch.Local
{
    public readonly struct SkillArtworkBinding
    {
        public readonly string CharacterId,Slot,EffectId,AbilityId;
        public string Key=>CharacterId+"/"+Slot;
        public string ResourcePath=>"MonsterPouch/UI/SkillIcons/"+Key;
        public SkillArtworkBinding(string character,string slot,string effect,string ability)
        {CharacterId=character;Slot=slot;EffectId=effect;AbilityId=ability;}
    }
    public static class SkillArtworkSlots
    {
        static readonly Dictionary<string,SkillArtworkBinding> bindings=new Dictionary<string,SkillArtworkBinding>(StringComparer.Ordinal);
        static readonly Dictionary<string,Sprite> sprites=new Dictionary<string,Sprite>(StringComparer.Ordinal);
        static bool loaded;
        static bool Real(TrickDefinition ability)=>ability!=null&&(!string.IsNullOrWhiteSpace(ability.EffectId)||!string.IsNullOrWhiteSpace(ability.Id))&&
            !AbilityBalance.IsRetiredArmorEffect(ability.EffectId??ability.Id);
        public static IEnumerable<SkillArtworkBinding> Enumerate(UnitDefinition runtime)
        {
            if(runtime==null||string.IsNullOrEmpty(runtime.Id))yield break;
            yield return new SkillArtworkBinding(runtime.Id,"basic",runtime.Id+"/basic",runtime.Id+"/basic");
            bool main=Real(runtime.BaseAbility)&&runtime.BaseAbility.EffectId!="martio-orbits";
            if(main)yield return Binding(runtime.Id,"main",runtime.BaseAbility);
            if(Real(runtime.PassiveAbility))yield return Binding(runtime.Id,main?"passive":"main",runtime.PassiveAbility);
            for(int i=0;i<3&&i<(runtime.Tricks?.Length??0);i++)
                if(Real(runtime.Tricks[i]))yield return Binding(runtime.Id,"trick"+(i+1),runtime.Tricks[i]);
        }
        static SkillArtworkBinding Binding(string id,string slot,TrickDefinition ability)=>new SkillArtworkBinding(id,slot,ability.EffectId??ability.Id,ability.Id);
        public static IEnumerable<SkillArtworkBinding> EnumerateRoster()
        {
            foreach(var character in Resources.LoadAll<CharacterDefinition>("MonsterPouch/Characters").OrderBy(c=>c.Id,StringComparer.Ordinal))
                foreach(var binding in Enumerate(character.CreateRuntimeDefinition()))yield return binding;
        }
        static void Load()
        {
            if(loaded)return;loaded=true;
            foreach(var value in EnumerateRoster())
            {
                bindings[value.Key]=value;
                if(!string.IsNullOrEmpty(value.EffectId))bindings[value.EffectId]=value;
                if(!string.IsNullOrEmpty(value.AbilityId)&&!bindings.ContainsKey(value.AbilityId))bindings[value.AbilityId]=value;
            }
        }
        public static bool TryBinding(string key,out SkillArtworkBinding binding)
        {Load();binding=default;return key!=null&&bindings.TryGetValue(key,out binding);}
        public static Sprite LoadIllustration(SkillArtworkBinding binding)
        {
            if(sprites.TryGetValue(binding.Key,out var cached)&&cached!=null)return cached;
            var sprite=Resources.Load<Sprite>(binding.ResourcePath);if(sprite!=null)sprites[binding.Key]=sprite;return sprite;
        }
        public static bool HasIllustration(string key)=>TryBinding(key,out var binding)&&LoadIllustration(binding)!=null;
        public static Sprite Get(string characterId,string slot)=>Get(characterId+"/"+slot);
        public static Sprite Get(string key)
        {
            if(!TryBinding(key,out var binding))return null;
            var explicitOverride=UiSpriteReferences.GetExplicitOverride(key)??UiSpriteReferences.GetExplicitOverride(binding.Key)??UiSpriteReferences.GetExplicitOverride(binding.EffectId)??UiSpriteReferences.GetExplicitOverride(binding.AbilityId);
            if(explicitOverride!=null)return explicitOverride;
            var authored=AuthoredIcon(binding);var original=UiSpriteReferences.GetImportedDefault(binding.AbilityId)??UiSpriteReferences.GetImportedDefault(binding.EffectId)??AbilityArtwork.GetCatalog(binding.EffectId);
            if(authored!=null&&!SameArtwork(authored,original))return authored;
            return LoadIllustration(binding);
        }
        static Sprite AuthoredIcon(SkillArtworkBinding binding)
        {
            var character=CharacterUiArtwork.GetCharacter(binding.CharacterId);if(character==null)return null;
            if(binding.Slot.StartsWith("trick",StringComparison.Ordinal)&&int.TryParse(binding.Slot.Substring(5),out int index))
                return index>0&&index<=(character.Upgrades?.Length??0)?character.Upgrades[index-1]?.Icon:null;
            var ability=character.Ability;
            return ability!=null&&(ability.Definition?.EffectId==binding.EffectId||ability.Definition?.Id==binding.AbilityId)?ability.Icon:null;
        }
        public static bool SameArtwork(Sprite a,Sprite b)
        {
            if(a==b)return true;if(a==null||b==null||a.texture!=b.texture)return false;
            var ar=a.rect;var br=b.rect;return Mathf.Abs(ar.x-br.x)<=2&&Mathf.Abs(ar.y-br.y)<=2&&Mathf.Abs(ar.width-br.width)<=2&&Mathf.Abs(ar.height-br.height)<=2;
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetCache(){loaded=false;bindings.Clear();sprites.Clear();}
    }
}
