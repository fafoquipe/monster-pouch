using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using MonsterPouch.Local;
using UnityEditor;
using UnityEngine;
using Debug=UnityEngine.Debug;

// Only this Editor assembly launches the local translator, and only after the
// explicit save command. Character proper names and the vault are never inputs.
public static class MonsterPouchAuthoredNameControls
{
    sealed class Job
    {
        public UnityEngine.Object target;
        public string sourcePath,targetPath,autoPath,sourceAtSave,targetAtSave,autoAtSave;
        public Task<TranslationOutput> task;
    }
    sealed class TranslationOutput {public bool success;public string json,error;}
    [Serializable] sealed class TranslationJson {public string translatedText=string.Empty;}
    sealed class Suggestion {public string targetPath,autoPath,text,sourcePath,source;}
    static readonly Dictionary<int,Job> Jobs=new Dictionary<int,Job>();
    static readonly Dictionary<int,Func<string>> Messages=new Dictionary<int,Func<string>>();
    static readonly Dictionary<int,Suggestion> Suggestions=new Dictionary<int,Suggestion>();

    public static void Draw(SerializedObject owner,string esPath,string enPath,string autoEsPath,string autoEnPath,string initialEs,string initialEn)
    {
        var es=owner.FindProperty(esPath);var en=owner.FindProperty(enPath);
        if(es==null||en==null)return;
        EditorGUILayout.LabelField(BalanceText.L("Chosen name","Nombre elegido"),EditorStyles.boldLabel);
        EditorGUI.BeginChangeCheck();
        string shownEs=EditorGUILayout.DelayedTextField(BalanceText.L("Name · ES","Nombre · ES"),string.IsNullOrEmpty(es.stringValue)?initialEs??"":es.stringValue);
        if(EditorGUI.EndChangeCheck())
        {
            es.stringValue=shownEs;
            if(!string.IsNullOrWhiteSpace(shownEs)) SaveAndTranslate(owner,esPath,enPath,autoEnPath,shownEs,"es","en");
        }
        EditorGUI.BeginChangeCheck();
        string shownEn=EditorGUILayout.DelayedTextField(BalanceText.L("Name · EN","Nombre · EN"),string.IsNullOrEmpty(en.stringValue)?initialEn??"":en.stringValue);
        if(EditorGUI.EndChangeCheck())
        {
            en.stringValue=shownEn;
            if(!string.IsNullOrWhiteSpace(shownEn)) SaveAndTranslate(owner,enPath,esPath,autoEsPath,shownEn,"en","es");
        }
        int id=owner.targetObject.GetInstanceID();
        using(new EditorGUI.DisabledScope(Jobs.ContainsKey(id)))
        using(new EditorGUILayout.HorizontalScope())
        {
            if(GUILayout.Button(BalanceText.L("Save ES → translate EN","Guardar ES → traducir EN")))
                SaveAndTranslate(owner,esPath,enPath,autoEnPath,shownEs,"es","en");
            if(GUILayout.Button(BalanceText.L("Save EN → translate ES","Guardar EN → traducir ES")))
                SaveAndTranslate(owner,enPath,esPath,autoEsPath,shownEn,"en","es");
        }
        if(Messages.TryGetValue(id,out var message))EditorGUILayout.HelpBox(message(),MessageType.None);
        if(Suggestions.TryGetValue(id,out var proposal))
        {
            EditorGUILayout.HelpBox(BalanceText.L("Suggested translation: ","Traducción propuesta: ")+proposal.text,MessageType.Info);
            if(GUILayout.Button(BalanceText.L("Apply reviewed suggestion","Aplicar propuesta revisada")))
            {
                owner.Update();
                if(owner.FindProperty(proposal.sourcePath)?.stringValue==proposal.source)
                {
                    owner.FindProperty(proposal.targetPath).stringValue=proposal.text;
                    owner.FindProperty(proposal.autoPath).stringValue=proposal.text;
                    owner.ApplyModifiedProperties();AssetDatabase.SaveAssetIfDirty(owner.targetObject);
                    Suggestions.Remove(id);
                }
                else Messages[id]=()=>BalanceText.L("Source changed; save it again before applying a translation.","El origen cambió; guárdalo de nuevo antes de aplicar una traducción.");
            }
        }
    }
    internal static void SaveAndTranslate(SerializedObject owner,string sourcePath,string targetPath,string autoPath,string shownSource,string sourceLanguage,string targetLanguage)
    {
        if(string.IsNullOrWhiteSpace(shownSource))
        {Messages[owner.targetObject.GetInstanceID()]=()=>BalanceText.L("Choose a name before translating.","Elige un nombre antes de traducir.");return;}
        owner.FindProperty(sourcePath).stringValue=shownSource;
        owner.ApplyModifiedProperties();AssetDatabase.SaveAssetIfDirty(owner.targetObject);
        var fresh=new SerializedObject(owner.targetObject);fresh.Update();
        var job=new Job {
            target=owner.targetObject,sourcePath=sourcePath,targetPath=targetPath,autoPath=autoPath,
            sourceAtSave=fresh.FindProperty(sourcePath).stringValue,targetAtSave=fresh.FindProperty(targetPath).stringValue,
            autoAtSave=fresh.FindProperty(autoPath).stringValue
        };
        int id=owner.targetObject.GetInstanceID();Jobs[id]=job;Suggestions.Remove(id);
        Messages[id]=()=>BalanceText.L("Original saved. Translating this name locally…","Original guardado. Traduciendo este nombre localmente…");
        string root=Path.GetFullPath(Path.Combine(Application.dataPath,".."));
        job.task=Task.Run(()=>RunLocal(root,job.sourceAtSave,sourceLanguage,targetLanguage));
        EditorApplication.update-=Poll;EditorApplication.update+=Poll;
    }
    static void Poll()
    {
        foreach(var pair in Jobs.ToArray())
        {
            var job=pair.Value;if(!job.task.IsCompleted)continue;
            Jobs.Remove(pair.Key);
            if(job.target==null)continue;
            try
            {
                var output=job.task.GetAwaiter().GetResult();
                if(!output.success)throw new InvalidOperationException(output.error);
                var translated=JsonUtility.FromJson<TranslationJson>(output.json.Trim().TrimStart('\ufeff'))?.translatedText;
                if(string.IsNullOrWhiteSpace(translated))throw new InvalidDataException("Local translator returned no translatedText.");
                var serialized=new SerializedObject(job.target);serialized.Update();
                string currentSource=serialized.FindProperty(job.sourcePath).stringValue,currentTarget=serialized.FindProperty(job.targetPath).stringValue;
                if(AuthoredNameTranslationPolicy.CanApply(job.sourceAtSave,currentSource,job.targetAtSave,currentTarget,job.autoAtSave))
                {
                    serialized.FindProperty(job.targetPath).stringValue=translated;serialized.FindProperty(job.autoPath).stringValue=translated;
                    serialized.ApplyModifiedProperties();AssetDatabase.SaveAssetIfDirty(job.target);
                    Messages[pair.Key]=()=>BalanceText.L("Automatic translation saved. Both names remain editable.","Traducción automática guardada. Ambos nombres siguen editables.");
                }
                else
                {
                    Suggestions[pair.Key]=new Suggestion{targetPath=job.targetPath,autoPath=job.autoPath,text=translated,sourcePath=job.sourcePath,source=job.sourceAtSave};
                    Messages[pair.Key]=()=>BalanceText.L("Existing/manual or concurrent edits preserved; review the suggestion.","Se conservaron las traducciones manuales o ediciones concurrentes; revisa la propuesta.");
                }
            }
            catch(Exception error)
            {
                Debug.LogWarning("Authored name translation: "+error.Message);
                string details=error.Message;
                Messages[pair.Key]=()=>BalanceText.L("Translation unavailable; original and existing translation preserved. ","Traducción no disponible; se conservaron el original y la traducción existente. ")+BalanceEditorLabels.TranslationError(details);
            }
        }
        if(Jobs.Count==0)EditorApplication.update-=Poll;
        UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
    }
    static TranslationOutput RunLocal(string root,string name,string source,string target)
    {
        string folder=Path.Combine(root,"tools/editor-translation");
        string python=Path.Combine(folder,".venv/Scripts/python.exe"),script=Path.Combine(folder,"translate.py");
        if(!File.Exists(python)||!File.Exists(script))return new TranslationOutput{error="Install the local tools/editor-translation engine first. No external service was contacted."};
        var start=new ProcessStartInfo {FileName=python,Arguments=Quote(script)+" "+source+" "+target,WorkingDirectory=root,
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
            StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
        start.EnvironmentVariables["PYTHONDONTWRITEBYTECODE"]="1";
        using(var process=new Process{StartInfo=start})
        {
            process.Start();
            var output=process.StandardOutput.ReadToEndAsync();var errors=process.StandardError.ReadToEndAsync();
            byte[] input=new UTF8Encoding(false).GetBytes(name);process.StandardInput.BaseStream.Write(input,0,input.Length);process.StandardInput.Close();
            if(!process.WaitForExit(45000)){process.Kill();return new TranslationOutput{error="Local translation timed out; no translation was replaced."};}
            string json=output.GetAwaiter().GetResult(),error=errors.GetAwaiter().GetResult();
            return new TranslationOutput{success=process.ExitCode==0,json=json,error=process.ExitCode==0?null:"Local translation failed: "+error.Substring(0,Math.Min(240,error.Length))};
        }
    }
    static string Quote(string value)
    {
        var quoted=new StringBuilder("\"");int slashes=0;
        foreach(char c in value)
        {
            if(c=='\\'){slashes++;continue;}
            quoted.Append('\\',c=='"'?slashes*2+1:slashes);quoted.Append(c);slashes=0;
        }
        quoted.Append('\\',slashes*2);quoted.Append('"');return quoted.ToString();
    }
}
