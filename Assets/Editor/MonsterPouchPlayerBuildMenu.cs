using System;
using UnityEditor;
using UnityEngine;

// The player path always uses the ordinary save/profile bootstrap and an upload key.
public sealed class MonsterPouchPlayerBuildMenu : EditorWindow
{
    const string Package = "monsters_of_eronya.moe";
    const string LastCodeKey = "MonstersOfEronya.Play.LastUploadedVersionCode";
    int lastUploaded, versionCode;
    string versionName = "1.0";
    bool bundle;

    [MenuItem("Monster Pouch/Build/Jugadores APK...")]
    public static void OpenPlayers() => Open(false);
    [MenuItem("Monster Pouch/Build/Play AAB...")]
    public static void OpenPlay() => Open(true);
    static void Open(bool play)
    {
        var window=GetWindow<MonsterPouchPlayerBuildMenu>(true,"Monsters of Eronya — Jugadores/Play");
        window.bundle=play;
    }

    void OnEnable()
    {
        lastUploaded = EditorPrefs.GetInt(LastCodeKey,0);
        versionCode = Math.Max(1,lastUploaded+1);
    }

    void OnGUI()
    {
        EditorGUILayout.LabelField("Versión para jugadores",EditorStyles.boldLabel);
        EditorGUILayout.LabelField("Identificador",Package);
        EditorGUILayout.LabelField("Nombre","Monsters of Eronya");
        EditorGUILayout.HelpBox("Indica el mayor código de versión ya subido a cualquier pista de Play Console. Usa 0 únicamente si aún no has subido ninguna versión.",MessageType.Info);
        lastUploaded = EditorGUILayout.IntField("Último código subido",lastUploaded);
        versionCode = EditorGUILayout.IntField("Nuevo código",versionCode);
        versionName = EditorGUILayout.TextField("Versión visible",versionName);
        EditorGUILayout.HelpBox("La clave de subida debe estar registrada con BuildTools/Configure-AndroidUploadSigning.ps1. Se usa DPAPI de tu cuenta Windows. Este panel no crea claves, borra progreso ni publica.",MessageType.Info);
        bool invalid = lastUploaded<0 || versionCode<=lastUploaded || versionCode<=0 || versionCode>2100000000 || string.IsNullOrWhiteSpace(versionName);
        bool busy = EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode || UnityEditor.BuildPipeline.isBuildingPlayer;
        using(new EditorGUI.DisabledScope(invalid || busy || !MonsterPouchReleaseSigning.HasConfiguration))
        {
            if(GUILayout.Button(bundle?"Crear AAB firmado para Play":"Crear APK firmado para jugadores")) Build(bundle);
        }
        if(!MonsterPouchReleaseSigning.HasConfiguration)
            EditorGUILayout.HelpBox("Falta registrar una clave de subida. Reutiliza la existente si ya hay una; no se usará la firma de depuración.",MessageType.Warning);
    }

    void Build(bool bundle)
    {
        try
        {
            var request = new MonsterPouchAndroidBuild.Request {
                applicationIdentifier=Package, expectedApplicationIdentifier=Package,
                channel=bundle?"Play":"Beta", format=bundle?"AAB":"APK",
                development=false, unlockAllContent=false, architectures="ARM64",
                uploadKeyConfigured=true, useStoredUploadKey=true,
                versionCode=versionCode,lastPublishedVersionCode=lastUploaded,versionName=versionName
            };
            MonsterPouchAndroidBuild.ValidateRecipe(request);
            // This preference records the operator's reference, never a claim that this build was uploaded.
            EditorPrefs.SetInt(LastCodeKey,lastUploaded);
            string json=JsonUtility.ToJson(request);
            if(bundle) MonsterPouchAndroidBuild.RequestPlayFromJson(json);
            else MonsterPouchAndroidBuild.RequestBetaFromJson(json);
        }
        catch(Exception error) { EditorUtility.DisplayDialog("No se inició la compilación",error.Message,"Cerrar"); }
    }
}
