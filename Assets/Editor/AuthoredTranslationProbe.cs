#if UNITY_EDITOR
using System;
using System.IO;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using UnityEditor;
using UnityEngine;

public static class AuthoredTranslationProbe
{
    [Serializable] sealed class Result {public string english,spanish,error;public bool preservedSource;}
    public static async void Run()
    {
        var result = new Result();
        string path = AssetDatabase.GenerateUniqueAssetPath("Assets/Editor/TranslationProbe.asset");
        var attack = ScriptableObject.CreateInstance<CharacterAttack>();
        async Task<string> Check(string text, bool spanish)
        {
            string src = spanish ? "DisplayNameEs" : "DisplayNameEn";
            string dst = spanish ? "DisplayNameEn" : "DisplayNameEs";
            var serialized = new SerializedObject(attack);
            serialized.FindProperty(dst).stringValue = "";
            serialized.ApplyModifiedProperties();
            MonsterPouchAuthoredNameControls.SaveAndTranslate(serialized,src,dst,"Auto"+dst,text,
                spanish ? "es" : "en",spanish ? "en" : "es");
            var deadline = DateTime.UtcNow.AddSeconds(65);
            while (DateTime.UtcNow < deadline)
            {
                await Task.Delay(150);
                serialized.Update();
                if (string.IsNullOrWhiteSpace(serialized.FindProperty(dst).stringValue)) continue;
                var unit = new UnitDefinition();
                attack.Apply(unit);
                result.preservedSource &= GameText.BasicAttackName(unit,spanish) == text;
                return GameText.BasicAttackName(unit,!spanish);
            }
            throw new TimeoutException("No se guardó la traducción del campo " + src);
        }
        try
        {
            result.preservedSource = true;
            AssetDatabase.CreateAsset(attack,path);
            result.english = await Check("Escudo de piedra",true);
            result.spanish = await Check("Shield of fire",false);
        }
        catch(Exception exception){ result.error=exception.ToString(); }
        finally
        {
            AssetDatabase.DeleteAsset(path);
            string output=Path.Combine("Logs","local-validation","editor-name-translation.json");
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            File.WriteAllText(output,JsonUtility.ToJson(result,true));
        }
    }
}
#endif
