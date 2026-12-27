using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// The open-editor path survives the assembly reload required to switch platforms.
[InitializeOnLoad]
public static class MonsterPouchAndroidBuild
{
    public const string BotBetaTitle="Monsters of Eronya Beta";
    const string PendingKey="MonsterPouch.AndroidBuild.Pending";
    const string PhaseKey="MonsterPouch.AndroidBuild.Phase";
    const string TargetKey="MonsterPouch.AndroidBuild.OriginalTarget";
    const string ReadyKey="MonsterPouch.AndroidBuild.ReadyAfter";
    const string Scene="Assets/Scenes/main-scene.unity";
    static bool busy;
    static string Root=>Path.GetFullPath(Path.Combine(Application.dataPath,".."));

    [Serializable] public sealed class Request
    {
        public string outputDirectory;
        public string applicationIdentifier;
        public string architectures="ARM64";
        public bool development=true;
        public bool unlockAllContent;
        public bool showCompletionDialog=true;
        // Legacy remains the default for all existing menus/bridge/batch callers.
        public string channel="Legacy",format="APK",expectedApplicationIdentifier,versionName;
        public int versionCode,lastPublishedVersionCode=-1;
        public bool uploadKeyConfigured;
        public bool useStoredUploadKey;
        public bool botBeta;
        public bool internalPlayTest;
        public bool playAssetDelivery; // Explicit Play AAB opt-in; never creates an OBB for APK channels.
    }
    [Serializable] public sealed class Result
    {
        public string status="Pending",startedUtc,completedUtc,unityVersion,applicationIdentifier;
        public string apkPath,sha256,architectures,backend="IL2CPP",orientation="Portrait",signing="Android debug key";
        public string sdk,ndk,jdk,error,originalBuildTarget;
        public bool development=true,settingsRestored,platformRestored;
        public bool unlockAllContent;
        public string savedLocalTime,timeZone;
        public long bytes;
        public long maximumBytes=MonsterPouchAndroidBuildBudget.MaximumBytes;
        public bool withinSizeBudget;
        public double seconds;
        public string[] warnings;
        public string channel,format,artifactPath,aabPath,versionName;
        public int versionCode,lastPublishedVersionCode;
        public int targetSdk,minSdk;
        public bool botBeta;
        public bool internalPlayTest;
        public string productName;
        public string signingCompatibility="Not verified against an earlier APK certificate";
        public bool playAssetDelivery;
    }

    static MonsterPouchAndroidBuild(){EditorApplication.update+=ContinueEditorBuild;}

    [MenuItem(MonsterPouchAndroidDeveloperVariant.MenuPath)]
    public static void BuildDeveloperFromMenu()=>RequestFromJson("{\"development\":true,\"unlockAllContent\":true}");

    [MenuItem(MonsterPouchAndroidDeveloperVariant.MenuPath,true)]
    static bool CanBuildDeveloper()=>CanBuild();

    static bool CanBuild()=>!EditorApplication.isPlayingOrWillChangePlaymode&&!EditorApplication.isCompiling&&!EditorApplication.isUpdating&&!TestsRunning&&
        !BuildPipeline.isBuildingPlayer&&string.IsNullOrEmpty(SessionState.GetString(PendingKey,""));

    static bool TestsRunning=>(bool)typeof(UnityEditor.TestTools.TestRunner.Api.TestRunnerApi)
        .GetMethod("IsRunActive",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,null);

    // Callable through MonsterPouchLocalBridge without opening a second editor.
    public static string RequestFromJson(string json)
        =>QueueRequest(JsonUtility.FromJson<Request>(string.IsNullOrEmpty(json)?"{}":json));

    public static string UseArm64Default()
    {
        EnsureIdle();
        if(!string.IsNullOrEmpty(SessionState.GetString(PendingKey,"")))
            throw new InvalidOperationException("Ya hay una compilación Android pendiente.");
        PlayerSettings.Android.targetArchitectures=AndroidArchitecture.ARM64;
        AssetDatabase.SaveAssets();
        return "Android default saved: ARM64.";
    }

    public static string RequestBetaFromJson(string json)=>RequestChannel(json,"Beta","APK",false);
    public static string RequestPlayFromJson(string json)=>RequestChannel(json,"Play","AAB",false);
    public static string RequestDevUpgradeFromJson(string json)=>RequestChannel(json,"DevUpgrade","APK",true);
    public static string PreviewRecipeFromJson(string json)
    {
        var request=Normalize(JsonUtility.FromJson<Request>(string.IsNullOrEmpty(json)?"{}":json));
        ValidateSigningAndDefines(request);
        return JsonUtility.ToJson(request,true); // No queue, directory creation, settings mutation or build.
    }

    static string RequestChannel(string json,string channel,string format,bool development)
    {
        var request=new Request {channel=channel,format=format,development=development,unlockAllContent=development,architectures="ARM64"};
        if(!string.IsNullOrEmpty(json))JsonUtility.FromJsonOverwrite(json,request);
        if(request.channel!=channel||request.format!=format)throw new ArgumentException("El entrypoint no permite cambiar su canal/formato.");
        return QueueRequest(request);
    }
    static string QueueRequest(Request input)
    {
        EnsureIdle();
        if(!string.IsNullOrEmpty(SessionState.GetString(PendingKey,"")))throw new InvalidOperationException("Ya hay una compilación Android pendiente.");
        var request=Normalize(input);
        ValidateSigningAndDefines(request);
        ValidateModule();
        Directory.CreateDirectory(request.outputDirectory);
        SessionState.SetInt(TargetKey,(int)EditorUserBuildSettings.activeBuildTarget);
        SessionState.SetString(PendingKey,JsonUtility.ToJson(request));
        SessionState.SetString(PhaseKey,"switch");
        return "Compilación Android encolada: "+request.outputDirectory;
    }

    // -buildTarget Android must be supplied before Unity loads/compiles the project.
    public static void BuildBatch()
    {
        Request request=null;Result result=null;
        try
        {
            string[] args=Environment.GetCommandLineArgs();int index=Array.IndexOf(args,"-monsterPouchBuildRequest");
            if(index<0||index+1>=args.Length)throw new ArgumentException("Falta -monsterPouchBuildRequest <archivo.json>.");
            request=Normalize(JsonUtility.FromJson<Request>(File.ReadAllText(args[index+1])));
            if(EditorUserBuildSettings.activeBuildTarget!=BuildTarget.Android)throw new InvalidOperationException("Inicia Unity con -buildTarget Android.");
            EnsureIdle();result=RunBuild(request);result.platformRestored=true;Complete(request,result);
        }
        catch(Exception ex)
        {
            Debug.LogException(ex);
            if(request!=null){result=result??NewResult();result.status="Failed";result.error=ex.ToString();Complete(request,result);}
        }
        EditorApplication.Exit(result!=null&&result.status=="Succeeded"?0:1);
    }

    static void ContinueEditorBuild()
    {
        if(busy||EditorApplication.isCompiling||EditorApplication.isUpdating||BuildPipeline.isBuildingPlayer||TestsRunning)return;
        string json=SessionState.GetString(PendingKey,"");if(string.IsNullOrEmpty(json))return;
        var request=JsonUtility.FromJson<Request>(json);
        var original=(BuildTarget)SessionState.GetInt(TargetKey,(int)BuildTarget.StandaloneWindows64);
        try
        {
            string phase=SessionState.GetString(PhaseKey,"switch");
            if(phase=="switch")
            {
                EnsureIdle();SessionState.SetString(PhaseKey,"build");
                SessionState.SetFloat(ReadyKey,(float)EditorApplication.timeSinceStartup+2);
                if(EditorUserBuildSettings.activeBuildTarget!=BuildTarget.Android&&
                    !EditorUserBuildSettings.SwitchActiveBuildTargetAsync(BuildTargetGroup.Android,BuildTarget.Android))
                    throw new InvalidOperationException("Unity no pudo activar Android.");
                return;
            }
            if(EditorApplication.timeSinceStartup<SessionState.GetFloat(ReadyKey,0))return;
            if(phase=="build")
            {
                if(EditorUserBuildSettings.activeBuildTarget!=BuildTarget.Android)return;
                EnsureIdle();busy=true;Result result;
                try{result=RunBuild(request);}finally{busy=false;}
                result.originalBuildTarget=original.ToString();WriteResult(request,result);
                SessionState.SetString(PhaseKey,"restore");
                SessionState.SetFloat(ReadyKey,(float)EditorApplication.timeSinceStartup+2);
                if(original!=BuildTarget.Android&&
                    !EditorUserBuildSettings.SwitchActiveBuildTargetAsync(BuildPipeline.GetBuildTargetGroup(original),original))
                    throw new InvalidOperationException("El build Android terminó, pero Unity no pudo restaurar la plataforma "+original+".");
                return;
            }
            if(phase=="restore"&&EditorUserBuildSettings.activeBuildTarget==original)
            {
                var result=JsonUtility.FromJson<Result>(File.ReadAllText(ReportPath(request)));
                result.platformRestored=true;ClearPending();Complete(request,result);
            }
        }
        catch(Exception ex)
        {
            var result=File.Exists(ReportPath(request))?JsonUtility.FromJson<Result>(File.ReadAllText(ReportPath(request))):NewResult();
            result.status="Failed";result.error=ex.ToString();result.originalBuildTarget=original.ToString();
            WriteResult(request,result);Debug.LogException(ex);
            // Switching platforms can itself expose platform-specific compile errors.
            // Restore the prior target even if BuildPlayer was never reached.
            bool alreadyRestoring=SessionState.GetString(PhaseKey,"")=="restore";
            if(!alreadyRestoring&&EditorUserBuildSettings.activeBuildTarget!=original)
            {
                SessionState.SetString(PhaseKey,"restore");
                SessionState.SetFloat(ReadyKey,(float)EditorApplication.timeSinceStartup+2);
                if(EditorUserBuildSettings.SwitchActiveBuildTargetAsync(BuildPipeline.GetBuildTargetGroup(original),original))return;
            }
            result.platformRestored=EditorUserBuildSettings.activeBuildTarget==original;
            ClearPending();Complete(request,result);
        }
    }

    static Result RunBuild(Request request)
    {
        var result=NewResult();result.applicationIdentifier=request.applicationIdentifier;result.development=request.development;
        result.channel=request.channel;result.format=request.format;result.lastPublishedVersionCode=request.lastPublishedVersionCode;
        result.unlockAllContent=request.unlockAllContent;result.botBeta=request.botBeta;result.internalPlayTest=request.internalPlayTest;
        if(request.unlockAllContent)result.timeZone=MonsterPouchAndroidDeveloperVariant.TimeZone;
        bool bundle=request.format=="AAB";
        result.artifactPath=Path.Combine(request.outputDirectory,(request.unlockAllContent?"MoE dev_":"Monsters of Eronya_")+DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss")+(bundle?".aab":".apk"));
        if(bundle)result.aabPath=result.artifactPath;else result.apkPath=result.artifactPath;
        Directory.CreateDirectory(request.outputDirectory);
        var log=new StringBuilder();
        Application.LogCallback capture=(message,stack,type)=>{log.AppendLine("["+type+"] "+message);if(type==LogType.Exception||type==LogType.Error)log.AppendLine(stack);};
        Application.logMessageReceived+=capture;
        SettingsSnapshot saved=null; IDisposable developerIcon=null, uploadSigning=null;
        string previousJavaOptions=Environment.GetEnvironmentVariable("JAVA_TOOL_OPTIONS");
        try
        {
            if(request.useStoredUploadKey) uploadSigning=MonsterPouchReleaseSigning.UseConfiguredUploadKey();
            // Recheck after a platform reload, before Unity can write an APK.
            ValidateRecipe(request);ValidateSigningAndDefines(request);
            if(File.Exists(result.artifactPath)||HasArtifact(request.outputDirectory))
                throw new IOException("La carpeta ya contiene un APK/AAB; se conserva el resultado existente.");
            ValidateModule();ValidateTools(result);
            if(Application.platform==RuntimePlatform.WindowsEditor)
            {
                // Windows can remap the default TEMP socket path. Give both Java and
                // its Gradle daemon the same explicit directory for this build only.
                string sockets=Path.Combine(Root,"Library","mp-sockets").Replace('\\','/');
                Directory.CreateDirectory(sockets);
                Environment.SetEnvironmentVariable("JAVA_TOOL_OPTIONS",(previousJavaOptions??"")+" -Djdk.net.unixdomain.tmpdir=\""+sockets+"\"");
            }
            if(!File.Exists(Path.Combine(Root,Scene)))throw new FileNotFoundException("Falta la escena de inicio.",Scene);
            saved=new SettingsSnapshot();
            developerIcon=MonsterPouchDeveloperBuildIcon.UseForBuild(request.unlockAllContent);
            var architectures=SelectArchitectures(request.architectures);
            result.architectures=architectures.ToString();
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android,request.applicationIdentifier);
            if(request.versionCode>0)PlayerSettings.Android.bundleVersionCode=request.versionCode;
            if(!string.IsNullOrWhiteSpace(request.versionName))PlayerSettings.bundleVersion=request.versionName;
            result.versionCode=PlayerSettings.Android.bundleVersionCode;result.versionName=PlayerSettings.bundleVersion;
            if(request.unlockAllContent)PlayerSettings.productName="MoE dev";
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android,ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures=architectures;
            if(request.channel=="Play"||request.channel=="Beta")
            {
                // Freeze the tested release target instead of inheriting the highest installed SDK.
                PlayerSettings.Android.targetSdkVersion=(AndroidSdkVersions)36;
                PlayerSettings.productName=request.botBeta?BotBetaTitle:"Monsters of Eronya";
            }
            result.targetSdk=(int)PlayerSettings.Android.targetSdkVersion;
            result.minSdk=(int)PlayerSettings.Android.minSdkVersion;
            result.productName=PlayerSettings.productName;
            PlayerSettings.defaultInterfaceOrientation=UIOrientation.Portrait;
            PlayerSettings.allowedAutorotateToPortrait=true;PlayerSettings.allowedAutorotateToPortraitUpsideDown=false;
            PlayerSettings.allowedAutorotateToLandscapeLeft=false;PlayerSettings.allowedAutorotateToLandscapeRight=false;
            if(request.unlockAllContent || (request.botBeta && request.channel=="Beta"))PlayerSettings.Android.useCustomKeystore=false;
            result.signing=request.channel=="Play"?"Configured upload key; Play app-signing certificate not inspected":
                PlayerSettings.Android.useCustomKeystore?"Configured custom keystore":"Android debug key";
            PlayerSettings.Android.buildApkPerCpuArchitecture=false;
            EditorUserBuildSettings.buildAppBundle=bundle;EditorUserBuildSettings.exportAsGoogleAndroidProject=false;
            if(request.channel!="Legacy")PlayerSettings.Android.splitApplicationBinary=request.playAssetDelivery;
            result.playAssetDelivery=bundle&&PlayerSettings.Android.splitApplicationBinary;
            if(request.channel!="Legacy")
            {
                EditorUserBuildSettings.development=request.development;
                EditorUserBuildSettings.allowDebugging=false;EditorUserBuildSettings.connectProfiler=false;
            }
            var options=MonsterPouchAndroidDeveloperVariant.Options(
                Scene,result.artifactPath,request.development,request.unlockAllContent);
            if(request.internalPlayTest)
                options.extraScriptingDefines=(options.extraScriptingDefines??Array.Empty<string>()).Concat(new[]{"ERONYA_INTERNAL_PLAY"}).ToArray();
            if(request.botBeta)
                options.extraScriptingDefines=(options.extraScriptingDefines??Array.Empty<string>()).Concat(
                    request.channel=="Play" ? new[]{"ERONYA_BOT_BETA","ERONYA_BOT_BETA_STORE"} : new[]{"ERONYA_BOT_BETA"}).ToArray();
            BuildReport report;
            SessionState.SetBool("Eronya.Build.BotBeta",request.botBeta);
            try { report=BuildPipeline.BuildPlayer(options); }
            finally { SessionState.EraseBool("Eronya.Build.BotBeta"); }
            result.seconds=report.summary.totalTime.TotalSeconds;
            MonsterPouchAndroidBuildBudget.WriteReport(report,request.outputDirectory);
            result.warnings=report.steps.SelectMany(s=>s.messages).Where(m=>m.type==LogType.Warning).Select(m=>m.content).Distinct().ToArray();
            if(report.summary.result!=BuildResult.Succeeded||!File.Exists(result.artifactPath))
                throw new InvalidOperationException("Unity: "+report.summary.result+"; errores="+report.summary.totalErrors+". Consulta build.log.");
            result.bytes=new FileInfo(result.artifactPath).Length;
            MonsterPouchAndroidBuildBudget.Validate(result.bytes);
            result.withinSizeBudget=true;
            if(request.unlockAllContent)
            {
                // Stamp the actual save time, after compilation, not the time the button was clicked.
                result.savedLocalTime=MonsterPouchAndroidDeveloperVariant.Timestamp(DateTimeOffset.UtcNow);
                string savedApk=Path.Combine(request.outputDirectory,"MoE dev_"+result.savedLocalTime+".apk");
                File.Move(result.artifactPath,savedApk); // Never overwrite an existing file.
                result.artifactPath=savedApk;
                result.apkPath=result.artifactPath;
            }
            using(var hash=SHA256.Create())using(var file=File.OpenRead(result.artifactPath))
                result.sha256=BitConverter.ToString(hash.ComputeHash(file)).Replace("-","").ToLowerInvariant();
            result.status="Succeeded";
        }
        catch(Exception ex){result.status="Failed";result.error=ex.ToString();Debug.LogException(ex);}
        finally
        {
            Environment.SetEnvironmentVariable("JAVA_TOOL_OPTIONS",previousJavaOptions);
            try{try{developerIcon?.Dispose();}finally{try{if(saved!=null)saved.Restore();}finally{uploadSigning?.Dispose();}}result.settingsRestored=true;}
            catch(Exception ex){result.status="Failed";result.error+="\nRestauración de ajustes: "+ex;}
            Application.logMessageReceived-=capture;
            // Unity may remove the target directory while cleaning a failed
            // Gradle/IL2CPP build. Recreate it before persisting diagnostics.
            Directory.CreateDirectory(request.outputDirectory);
            File.WriteAllText(Path.Combine(request.outputDirectory,"build.log"),log.ToString(),Encoding.UTF8);
            WriteResult(request,result);
        }
        return result;
    }

    static Request Normalize(Request request)
    {
        request=request??new Request();
        if(string.IsNullOrWhiteSpace(request.applicationIdentifier))request.applicationIdentifier=PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
        if(request.development)request.unlockAllContent=true;
        if(request.unlockAllContent)
        {
            if(!request.development)throw new ArgumentException("Los desbloqueos requieren una Developer Build.");
            request.applicationIdentifier=MonsterPouchAndroidDeveloperVariant.ApplicationIdentifier(request.applicationIdentifier);
            // The dev variant always has its own fresh directory, including callers of the JSON bridge.
            request.outputDirectory=MonsterPouchAndroidDeveloperVariant.OutputDirectory(Root,DateTimeOffset.UtcNow,Guid.NewGuid().ToString("N"));
        }
        if(!Regex.IsMatch(request.applicationIdentifier,@"^[A-Za-z][A-Za-z0-9_]*(\.[A-Za-z][A-Za-z0-9_]*)+$"))
            throw new ArgumentException("Identificador Android inválido: "+request.applicationIdentifier);
        if(string.IsNullOrEmpty(request.architectures))request.architectures="ARM64";
        ValidateRecipe(request);
        if(string.IsNullOrEmpty(request.outputDirectory))request.outputDirectory=Path.Combine(Root,"Builds","Android",DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss"));
        request.outputDirectory=Path.GetFullPath(request.outputDirectory);
        if(File.Exists(Path.Combine(request.outputDirectory,"build-report.json"))||HasArtifact(request.outputDirectory))
            throw new IOException("La carpeta ya contiene un resultado; elige una carpeta nueva para conservarlo.");
        return request;
    }

    // Pure validation: can be tested without queueing a build, reading keys or opening Unity.
    public static void ValidateRecipe(Request request)
    {
        if(request==null)throw new ArgumentNullException(nameof(request));
        if(request.internalPlayTest && (request.botBeta || request.channel!="Play" || request.applicationIdentifier!="monsters_of_eronya.moe" ||
            request.format!="AAB" || !request.useStoredUploadKey || !request.playAssetDelivery || request.development || request.unlockAllContent))
            throw new ArgumentException("La prueba interna requiere el AAB firmado del juego principal sin opciones de desarrollo.");
        if(!request.botBeta && request.applicationIdentifier=="monsters_of_eronya.moe.botbeta")
            throw new ArgumentException("El paquete de bots requiere su variante aislada.");
        if(request.botBeta && !(request.architectures=="ARM64" &&
            ((request.channel=="Beta" && request.applicationIdentifier=="monsters_of_eronya.moe.botbeta" && !request.useStoredUploadKey) ||
             (request.channel=="Play" && request.applicationIdentifier=="monsters_of_eronya.moe.botbeta" && request.useStoredUploadKey && request.playAssetDelivery))))
            throw new ArgumentException("La beta de bots requiere el APK aislado o el paquete firmado de Play con entrega de recursos.");
        if(request.playAssetDelivery&&(request.channel!="Play"||request.format!="AAB"))
            throw new ArgumentException("Los paquetes de recursos requieren el canal Play con formato AAB.");
        if(request.useStoredUploadKey && request.channel!="Play" && request.channel!="Beta")
            throw new ArgumentException("La firma almacenada sólo se usa para Jugadores/Beta y Play.");
        if(request.channel=="Legacy")
        {
            if(request.format!="APK"||request.versionCode!=0||request.lastPublishedVersionCode>=0)
                throw new ArgumentException("Versionado explícito y AAB requieren un canal Beta, Play o DevUpgrade.");
            return;
        }
        if(request.channel!="Beta"&&request.channel!="Play"&&request.channel!="DevUpgrade")
            throw new ArgumentException("Canales: Legacy, Beta, Play o DevUpgrade.");
        if(string.IsNullOrWhiteSpace(request.expectedApplicationIdentifier)||request.applicationIdentifier!=request.expectedApplicationIdentifier)
            throw new ArgumentException("La identidad Android debe coincidir exactamente con la identidad de referencia aportada para este canal.");
        if(!Regex.IsMatch(request.applicationIdentifier,@"^[A-Za-z][A-Za-z0-9_]*(\.[A-Za-z][A-Za-z0-9_]*)+$"))
            throw new ArgumentException("Identificador Android inválido.");
        if(request.versionCode<=0||request.lastPublishedVersionCode<0||request.versionCode<=request.lastPublishedVersionCode)
            throw new ArgumentException("Aporta versionCode positivo mayor que lastPublishedVersionCode (0 sólo si nunca se publicó ese canal).");
        if(string.IsNullOrWhiteSpace(request.versionName))throw new ArgumentException("Falta versionName explícito.");
        if(request.channel=="Play"&&request.versionCode>2100000000)throw new ArgumentException("Play admite versionCode hasta 2100000000.");
        bool devIdentifier=request.applicationIdentifier.EndsWith(".devbuild",StringComparison.Ordinal);
        if(request.channel=="DevUpgrade")
        {
            if(request.format!="APK"||!request.development||!request.unlockAllContent||!devIdentifier)
                throw new ArgumentException("DevUpgrade requiere APK Development, identidad .devbuild y variante DEV; no es distribución Play.");
            return;
        }
        if(request.development||request.unlockAllContent||devIdentifier)
            throw new ArgumentException("Beta y Play requieren release sin desbloqueos y una identidad distinta de .devbuild.");
        if(request.channel=="Beta"&&request.format!="APK")throw new ArgumentException("Beta produce un APK explícito.");
        if(request.channel=="Play"&&(request.format!="AAB"||request.architectures!="ARM64"||!request.uploadKeyConfigured))
            throw new ArgumentException("Play requiere AAB release ARM64 y confirmación de firma de subida ya configurada en Unity.");
    }

    static void ValidateSigningAndDefines(Request request)
    {
#if ERONYA_INTERNAL_PLAY
        throw new InvalidOperationException("Retira el símbolo de prueba interna del editor.");
#endif
        if(PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android).Split(';').Any(d=>d.Trim()=="ERONYA_INTERNAL_PLAY"))
            throw new InvalidOperationException("La prueba interna se activa solo en la solicitud de compilación.");
        // The beta adds fields to the local receipt format. Unity must compile both
        // Editor and Player with that schema, and only during the dedicated batch job.
#if ERONYA_BOT_BETA
        if(!request.botBeta || !Application.isBatchMode || Environment.GetEnvironmentVariable("ERONYA_BETA_BUILD")!="1")
            throw new InvalidOperationException("Retira el símbolo de beta antes de compilar otro canal.");
#else
        if(request.botBeta)throw new InvalidOperationException("La beta requiere el mismo esquema de guardado en Editor y Android.");
#endif
        if(PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android).Split(';').Any(d=>d.Trim()=="ERONYA_BOT_BETA" || d.Trim()=="ERONYA_BOT_BETA_STORE"))
            throw new InvalidOperationException("La beta de bots se selecciona por solicitud y nunca como ajuste global.");
        if(request.useStoredUploadKey && !MonsterPouchReleaseSigning.HasConfiguration)
            throw new InvalidOperationException("Falta la configuración local de la clave de subida DPAPI.");
        if(request.channel=="Play"&&!request.useStoredUploadKey&&(!PlayerSettings.Android.useCustomKeystore||
            string.IsNullOrWhiteSpace(PlayerSettings.Android.keystoreName)||string.IsNullOrWhiteSpace(PlayerSettings.Android.keyaliasName)))
            throw new InvalidOperationException("Configura la clave de subida y su alias en Unity antes de solicitar Play. El constructor no crea ni lee claves o contraseñas.");
        if((request.channel=="Play"||request.channel=="Beta")&&PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android)
            .Split(';').Any(d=>d.Trim()=="MONSTER_POUCH_ANDROID_DEVBUILD"))
            throw new InvalidOperationException("Elimina explícitamente el define DEV global antes de un build Beta/Play.");
    }
    static bool HasArtifact(string directory)=>Directory.Exists(directory)&&
        (Directory.GetFiles(directory,"*.apk").Length>0||Directory.GetFiles(directory,"*.aab").Length>0);
    static void EnsureIdle()
    {
        if(TestsRunning)throw new InvalidOperationException("Espera a que terminen las pruebas antes de compilar Android.");
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Sal de Play Mode antes de compilar Android.");
        if(EditorApplication.isCompiling||EditorApplication.isUpdating||BuildPipeline.isBuildingPlayer)throw new InvalidOperationException("Unity todavía está ocupado.");
        if(EditorUtility.scriptCompilationFailed)throw new InvalidOperationException("Corrige los errores de compilación C# antes de crear el APK.");
        for(int i=0;i<UnityEngine.SceneManagement.SceneManager.sceneCount;i++)
            if(UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).isDirty)throw new InvalidOperationException("Guarda las escenas modificadas antes de compilar; se compilan los archivos guardados.");
    }
    static string AndroidRoot=>Path.Combine(EditorApplication.applicationContentsPath,"PlaybackEngines","AndroidPlayer");
    static void ValidateModule()
    {
        if(!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android,BuildTarget.Android))
            throw new InvalidOperationException("Instala Android Build Support, Android SDK & NDK Tools y OpenJDK para Unity "+Application.unityVersion+" desde Unity Hub.");
        if(!Directory.Exists(Path.Combine(AndroidRoot,"Variations","il2cpp")))throw new DirectoryNotFoundException("Falta IL2CPP para Android en esta instalación de Unity.");
    }
    static AndroidArchitecture SelectArchitectures(string requested)
    {
        string libs=Path.Combine(AndroidRoot,"Variations","il2cpp","Development","Libs");
        bool arm64=Directory.Exists(Path.Combine(libs,"arm64-v8a")),armv7=Directory.Exists(Path.Combine(libs,"armeabi-v7a"));
        if(!arm64)throw new DirectoryNotFoundException("Faltan las bibliotecas Android IL2CPP ARM64.");
        if(requested.Equals("ARM64",StringComparison.OrdinalIgnoreCase))return AndroidArchitecture.ARM64;
        if(!requested.Equals("Auto",StringComparison.OrdinalIgnoreCase)&&!requested.Equals("Universal",StringComparison.OrdinalIgnoreCase))throw new ArgumentException("Arquitecturas: Auto, ARM64 o Universal.");
        if(requested.Equals("Universal",StringComparison.OrdinalIgnoreCase)&&!armv7)throw new DirectoryNotFoundException("Esta instalación no incluye ARMv7; usa ARM64.");
        return armv7?AndroidArchitecture.ARM64|AndroidArchitecture.ARMv7:AndroidArchitecture.ARM64;
    }
    static string ToolPath(string property,string bundled)
    {
        var type=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("UnityEditor.Android.AndroidExternalToolsSettings")).FirstOrDefault(t=>t!=null);
        string configured=type?.GetProperty(property,BindingFlags.Public|BindingFlags.Static)?.GetValue(null) as string;
        return string.IsNullOrEmpty(configured)?Path.Combine(AndroidRoot,bundled):configured;
    }
    static void ValidateTools(Result result)
    {
        result.sdk=ToolPath("sdkRootPath","SDK");result.ndk=ToolPath("ndkRootPath","NDK");result.jdk=ToolPath("jdkRootPath","OpenJDK");
        string[] files={Path.Combine(result.sdk,"platform-tools","adb.exe"),Path.Combine(result.ndk,"source.properties"),Path.Combine(result.jdk,"bin","java.exe")};
        foreach(string path in files)if(!File.Exists(path))throw new FileNotFoundException("Herramienta Android incompleta. Revisa Unity > Preferences > External Tools.",path);
        if(!Directory.Exists(Path.Combine(result.sdk,"platforms"))||!Directory.GetDirectories(Path.Combine(result.sdk,"platforms"),"android-*").Any())throw new DirectoryNotFoundException("El SDK no tiene plataformas Android instaladas.");
    }
    static Result NewResult()=>new Result {startedUtc=DateTime.UtcNow.ToString("O"),unityVersion=Application.unityVersion};
    static string ReportPath(Request request)=>Path.Combine(request.outputDirectory,"build-report.json");
    static void WriteResult(Request request,Result result){Directory.CreateDirectory(request.outputDirectory);File.WriteAllText(ReportPath(request),JsonUtility.ToJson(result,true),Encoding.UTF8);}
    static void Complete(Request request,Result result)
    {
        // Reports queued by the previous editor script used apkPath only.
        if(string.IsNullOrEmpty(result.artifactPath))result.artifactPath=result.apkPath;
        result.completedUtc=DateTime.UtcNow.ToString("O");
        if(result.status=="Succeeded")
        {
            File.WriteAllText(Path.Combine(request.outputDirectory,"SHA256.txt"),result.sha256+"  "+Path.GetFileName(result.artifactPath)+"\n",Encoding.UTF8);
            Debug.Log((request.format=="AAB"?"AAB Play listo: ":"APK Android listo: ")+result.artifactPath);
            // Both normal and DEV menu builds need a visible completion result.
            // Previously the normal APK was only announced in the Console.
            if(!Application.isBatchMode&&request.showCompletionDialog)
            {
                string title=request.format=="AAB"?"AAB Play listo":request.unlockAllContent?"Android Developer Build lista":"APK Android listo";
                if(EditorUtility.DisplayDialog(title,result.artifactPath,"Mostrar carpeta","Cerrar"))
                    EditorUtility.RevealInFinder(result.artifactPath);
            }
        }
        else
        {
            Debug.LogError("No se pudo crear el APK/AAB. Informe: "+ReportPath(request));
            if(!Application.isBatchMode&&request.showCompletionDialog&&EditorUtility.DisplayDialog("No se pudo crear el APK/AAB",
                "Consulta el informe y build.log en:\n"+request.outputDirectory,"Mostrar carpeta","Cerrar"))
                EditorUtility.RevealInFinder(request.outputDirectory);
        }
        // Completion is published last, after settings and platform restoration finish.
        WriteResult(request,result);
    }
    static void ClearPending(){SessionState.EraseString(PendingKey);SessionState.EraseString(PhaseKey);SessionState.EraseInt(TargetKey);SessionState.EraseFloat(ReadyKey);}

    sealed class SettingsSnapshot
    {
        public readonly string ProductName=PlayerSettings.productName;
        readonly bool splitApplicationBinary=PlayerSettings.Android.splitApplicationBinary;
        readonly string id=PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
        readonly ScriptingImplementation backend=PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android);
        readonly AndroidArchitecture architectures=PlayerSettings.Android.targetArchitectures;
        readonly string versionName=PlayerSettings.bundleVersion;
        readonly int versionCode=PlayerSettings.Android.bundleVersionCode;
        readonly AndroidSdkVersions targetSdk=PlayerSettings.Android.targetSdkVersion;
        readonly bool development=EditorUserBuildSettings.development,debugging=EditorUserBuildSettings.allowDebugging,profiler=EditorUserBuildSettings.connectProfiler;
        readonly UIOrientation orientation=PlayerSettings.defaultInterfaceOrientation;
        readonly bool portrait=PlayerSettings.allowedAutorotateToPortrait,upside=PlayerSettings.allowedAutorotateToPortraitUpsideDown,
            left=PlayerSettings.allowedAutorotateToLandscapeLeft,right=PlayerSettings.allowedAutorotateToLandscapeRight,
            customKey=PlayerSettings.Android.useCustomKeystore,split=PlayerSettings.Android.buildApkPerCpuArchitecture,
            bundle=EditorUserBuildSettings.buildAppBundle,export=EditorUserBuildSettings.exportAsGoogleAndroidProject;
        public void Restore()
        {
            var errors=new List<Exception>();
            foreach(var restore in new Action[] {
                ()=>PlayerSettings.productName=ProductName,
                ()=>PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android,id),
                ()=>PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android,backend),
                ()=>PlayerSettings.Android.targetArchitectures=architectures,
                ()=>PlayerSettings.defaultInterfaceOrientation=orientation,
                ()=>PlayerSettings.allowedAutorotateToPortrait=portrait,
                ()=>PlayerSettings.allowedAutorotateToPortraitUpsideDown=upside,
                ()=>PlayerSettings.allowedAutorotateToLandscapeLeft=left,
                ()=>PlayerSettings.allowedAutorotateToLandscapeRight=right,
                ()=>PlayerSettings.Android.useCustomKeystore=customKey,
                ()=>PlayerSettings.Android.buildApkPerCpuArchitecture=split,
                ()=>PlayerSettings.Android.splitApplicationBinary=splitApplicationBinary,
                ()=>EditorUserBuildSettings.buildAppBundle=bundle,
                ()=>EditorUserBuildSettings.exportAsGoogleAndroidProject=export,
                ()=>PlayerSettings.bundleVersion=versionName,
                ()=>PlayerSettings.Android.bundleVersionCode=versionCode,
                ()=>PlayerSettings.Android.targetSdkVersion=targetSdk,
                ()=>EditorUserBuildSettings.development=development,
                ()=>EditorUserBuildSettings.allowDebugging=debugging,
                ()=>EditorUserBuildSettings.connectProfiler=profiler
            })try{restore();}catch(Exception ex){errors.Add(ex);}
            if(errors.Count>0)throw new AggregateException("No se pudieron restaurar todos los ajustes Android.",errors);
        }
    }
}
