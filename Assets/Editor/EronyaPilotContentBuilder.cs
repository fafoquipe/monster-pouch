// Explicit bridge entry points only. The save filter is active only inside synchronous explicit commands.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Build;
using UnityEditor.AddressableAssets.Build.DataBuilders;
using UnityEditor.AddressableAssets.Build.Layout;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace MonsterPouch.EditorContent
{
    public static class EronyaPilotContentBuilder
    {
        const string SettingsFolder = "Assets/EronyaPilot/Addressables";
        const string SettingsPath = SettingsFolder + "/EronyaPilotSettings.asset";
        const string MaterialPath = "Assets/EronyaPilot/RevisionTint.mat";
        const string NaturalisPath = "Assets/art/Nations/Miniatures20261029/naturalis-miniature.png";
        const string GeotharPath = "Assets/art/Nations/Miniatures20261029/geothar-miniature.png";
        const string StableGroup = "Eronya Pilot Stable";
        const string MutableGroup = "Eronya Pilot Mutable";
        const string Label = "eronya-pilot";

        [Serializable] public sealed class Request
        {
            public string baseId = "qa-20261108";
            public string releaseId = "update-01";
            public string origin = "http://127.0.0.1:8765";
            public string artifactRoot = "EronyaContentArtifacts";
            public int revision;
            public string apkPath;
        }
        [Serializable] public sealed class FileRecord
        {
            public string path, sha256, group;
            public long bytes;
        }
        [Serializable] public sealed class SourceRecord
        {
            public string path, guid, sourceSha256, metaSha256, dependencyHash;
            public long sourceBytes;
            public string[] resourcesRoots;
        }
        [Serializable] public sealed class Manifest
        {
            public string baseId, releaseId, platform = "Android", origin, remoteLoadPath, utc, unityVersion, addressablesVersion;
            public string stateSha256, stateArchive, layoutArchive;
            public bool isUpdate;
            public double buildSeconds;
            public long bundleBytes, builtInBundleBytes, reusedBundleBytes, newBundleBytes;
            public string[] reusedBundles, newBundles;
            public FileRecord[] publicationFiles, activeBundles;
            public SourceRecord[] sources;
            public string apkNote = "No APK saving claim: Resources overlap is reported separately and requires comparable Player BuildReports.";
        }
        [Serializable] public sealed class ApkMeasurement
        {
            public string utc, apkPath, apkSha256, buildReportOutput, buildReportTarget, buildReportResult;
            public long apkBytes, reportTotalBytes;
            public PackedMeasurement[] pilotAssets;
            public string note = "packedSize is Unity serialized contribution, not APK compressed bytes. A matching baseline BuildReport is required to attribute APK change.";
        }
        [Serializable] public sealed class PackedMeasurement
        {
            public string path;
            public long packedBytes;
            public int occurrences;
            public string[] packedContainers;
        }

        // The argument is an absolute or project-relative JSON request file, never a shell command.
        public static void Configure(string requestPath) { using (EronyaPilotSaveGuard.Enter("Configure")) ConfigureCore(requestPath); }
        public static void BuildFull(string requestPath) { using (EronyaPilotSaveGuard.Enter("BuildFull")) BuildFullCore(requestPath); }
        public static void SetPilotRevision(string requestPath) { using (EronyaPilotSaveGuard.Enter("SetPilotRevision")) SetPilotRevisionCore(requestPath); }
        public static void BuildUpdate(string requestPath) { using (EronyaPilotSaveGuard.Enter("BuildUpdate")) BuildUpdateCore(requestPath); }

        static void ConfigureCore(string requestPath)
        {
            var r = Read(requestPath); RequireAndroid();
            var settings = AssetDatabase.LoadAssetAtPath<AddressableAssetSettings>(SettingsPath);
            var previous = AddressableAssetSettingsDefaultObject.Settings;
            if (previous != null && previous != settings)
                throw new InvalidOperationException("Another Addressables configuration is active. Explicitly reconcile it before activating this isolated pilot.");
            if (settings == null) settings = AddressableAssetSettings.Create(SettingsFolder, "EronyaPilotSettings", false, true);
            var stable = Group(settings, StableGroup, true);
            settings.DefaultGroup = stable;
            var mutable = Group(settings, MutableGroup, false);
            RequireSprite(NaturalisPath); RequireSprite(GeotharPath);
            Entry(settings, stable, NaturalisPath, "eronya/pilot/naturalis");
            Entry(settings, mutable, GeotharPath, "eronya/pilot/geothar");
            if (AssetDatabase.LoadAssetAtPath<Material>(MaterialPath) == null)
            {
                var shader = Shader.Find("UI/Default");
                if (shader == null) throw new InvalidOperationException("UI/Default shader is missing.");
                var material = new Material(shader) { name = "Eronya Pilot Revision Tint", color = Color.white };
                AssetDatabase.CreateAsset(material, MaterialPath);
            }
            Entry(settings, mutable, MaterialPath, "eronya/pilot/revision-tint");
            SetProfile(settings, AddressableAssetSettings.kRemoteBuildPath, WorkRelative(r));
            SetProfile(settings, AddressableAssetSettings.kRemoteLoadPath, Remote(r));
            settings.RemoteCatalogBuildPath.SetVariableByName(settings, AddressableAssetSettings.kRemoteBuildPath);
            settings.RemoteCatalogLoadPath.SetVariableByName(settings, AddressableAssetSettings.kRemoteLoadPath);
            settings.BuildRemoteCatalog = true;
            settings.DisableCatalogUpdateOnStartup = true; // The updater owns checking and user consent.
            settings.UniqueBundleIds = true;
            settings.OverridePlayerVersion = r.baseId;
            settings.ContentStateBuildPath = "Library/EronyaPilot/" + r.baseId + "/state-work/Android";
            settings.BuildAddressablesWithPlayerBuild = AddressableAssetSettings.PlayerBuildOption.DoNotBuildWithPlayer;
            int packed = settings.DataBuilders.FindIndex(b => b is BuildScriptPackedMode);
            if (packed < 0) throw new InvalidOperationException("Packed Mode builder is missing.");
            settings.ActivePlayerDataBuilderIndex = packed;
            EnsureFolder(AddressableAssetSettingsDefaultObject.kDefaultConfigFolder);
            AddressableAssetSettingsDefaultObject.Settings = settings;
            EditorUtility.SetDirty(settings); SavePilotAssets();
            Directory.CreateDirectory(BaseRoot(r));
            WriteJson(Path.Combine(BaseRoot(r), "configuration.json"), r);
            WriteJson(Path.Combine(BaseRoot(r), "resources-overlap.json"), new Manifest { sources = Sources() });
            Debug.Log("ERONYA_PILOT_CONFIGURED " + Remote(r) + " label=" + Label + " sprite=eronya/pilot/naturalis");
        }

        static void BuildFullCore(string requestPath)
        {
            var r = Read(requestPath); var settings = RequireConfigured(r);
            string baseDir = Path.Combine(BaseRoot(r), "base");
            if (Directory.Exists(baseDir)) throw new InvalidOperationException("Base archive already exists. Use a new baseId; never overwrite an original content state.");
            if (AssetDatabase.LoadAssetAtPath<Material>(MaterialPath).color != Color.white)
                throw new InvalidOperationException("FULL requires dedicated revision 0 (white). Call SetPilotRevision explicitly.");
            Build(r, settings, false, null, "full");
        }

        static void SetPilotRevisionCore(string requestPath)
        {
            var r = Read(requestPath); RequireConfigured(r);
            if (r.revision != 0 && r.revision != 1) throw new ArgumentException("revision must be 0 or 1.");
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            // Real serialized content change, dedicated to this pilot and reversible.
            material.color = r.revision == 0 ? Color.white : new Color(.99f, 1f, 1f, 1f);
            EditorUtility.SetDirty(material); AssetDatabase.SaveAssetIfDirty(material);
            Debug.Log("ERONYA_PILOT_REVISION " + r.revision + " " + Sha(MaterialPath));
        }

        static void BuildUpdateCore(string requestPath)
        {
            var r = Read(requestPath); var settings = RequireConfigured(r);
            string originalState = Path.Combine(BaseRoot(r), "base/addressables_content_state.bin");
            var baseline = LoadJson<Manifest>(Path.Combine(BaseRoot(r), "base/metadata.json"));
            if (Sha(originalState) != baseline.stateSha256) throw new InvalidOperationException("Original FULL content state checksum differs.");
            if (baseline.remoteLoadPath != Remote(r) || baseline.unityVersion != Application.unityVersion)
                throw new InvalidOperationException("Origin/platform/editor differ from the original FULL; create a separate base instead.");
            foreach (var source in Sources())
            {
                var original = baseline.sources.Single(s => s.path == source.path);
                if (source.guid != original.guid) throw new InvalidOperationException("Asset GUID changed: " + source.path);
                if (source.path != MaterialPath && source.dependencyHash != original.dependencyHash)
                    throw new InvalidOperationException("Only the dedicated revision material may change: " + source.path);
            }
            if (Sha(MaterialPath) == baseline.sources.Single(s => s.path == MaterialPath).sourceSha256)
                throw new InvalidOperationException("No pilot material content change. Call SetPilotRevision with revision=1 first.");
            var restricted = ContentUpdateScript.GatherModifiedEntries(settings, originalState);
            if (restricted == null || restricted.Count != 0)
                throw new InvalidOperationException("Stable group changed; this controlled update must reuse it. No automatic group migration was performed.");
            Build(r, settings, true, originalState, r.releaseId);
            if (Sha(originalState) != baseline.stateSha256) throw new InvalidOperationException("FULL state changed unexpectedly.");
        }

        // Invoke immediately after an explicitly requested APK build with DetailedBuildReport.
        // This reads the report; it does not build a Player or change PlayerSettings.
        public static void MeasureApk(string requestPath)
        {
            var r = Read(requestPath); RequireAndroid();
            var report = BuildReport.GetLatestReport();
            if (report == null) throw new InvalidOperationException("No Player BuildReport is available.");
            string apk = string.IsNullOrEmpty(r.apkPath) ? report.summary.outputPath : r.apkPath;
            if (!File.Exists(apk) || !string.Equals(Path.GetFullPath(apk), Path.GetFullPath(report.summary.outputPath), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The latest BuildReport must match the requested APK path exactly.");
            var rows = new List<PackedMeasurement>();
            foreach (string path in new[] { NaturalisPath, GeotharPath, MaterialPath })
            {
                long bytes = 0; int count = 0; var containers = new List<string>();
                foreach (var packed in report.packedAssets)
                foreach (var asset in packed.contents)
                    if (string.Equals(asset.sourceAssetPath, path, StringComparison.OrdinalIgnoreCase))
                    { bytes += checked((long)asset.packedSize); count++; containers.Add(packed.shortPath); }
                rows.Add(new PackedMeasurement { path = path, packedBytes = bytes, occurrences = count, packedContainers = containers.Distinct().ToArray() });
            }
            var measurement = new ApkMeasurement {
                utc = DateTime.UtcNow.ToString("o"), apkPath = Path.GetFullPath(apk), apkSha256 = Sha(apk), apkBytes = new FileInfo(apk).Length,
                buildReportOutput = report.summary.outputPath, buildReportTarget = report.summary.platform.ToString(), buildReportResult = report.summary.result.ToString(),
                reportTotalBytes = checked((long)report.summary.totalSize), pilotAssets = rows.ToArray()
            };
            string output = Path.Combine(BaseRoot(r), "measurements", r.releaseId + "-apk.json");
            if (File.Exists(output)) throw new IOException("Measurement exists; choose a new releaseId to preserve evidence.");
            WriteJson(output, measurement); Debug.Log("ERONYA_PILOT_APK_MEASURED " + output);
        }

        static void Build(Request r, AddressableAssetSettings settings, bool update, string originalState, string release)
        {
            SafeId(release);
            string releaseRoot = Path.Combine(BaseRoot(r), "releases", release);
            if (Directory.Exists(releaseRoot)) throw new IOException("Immutable release already exists: " + releaseRoot);
            Directory.CreateDirectory(Work(r));
            string[] beforeReports = Directory.Exists(Addressables.BuildReportPath) ? Directory.GetFiles(Addressables.BuildReportPath, "buildlayout_*.json") : new string[0];
            bool oldLayout = ProjectConfigData.GenerateBuildLayout;
            var oldFormat = ProjectConfigData.BuildLayoutReportFileFormat;
            AddressablesPlayerBuildResult result;
            try
            {
                ProjectConfigData.GenerateBuildLayout = true;
                ProjectConfigData.BuildLayoutReportFileFormat = ProjectConfigData.ReportFileFormat.JSON;
                if (update) result = ContentUpdateScript.BuildContentUpdate(settings, originalState);
                else AddressableAssetSettings.BuildPlayerContent(out result);
            }
            finally { ProjectConfigData.GenerateBuildLayout = oldLayout; ProjectConfigData.BuildLayoutReportFileFormat = oldFormat; }
            if (result == null || !string.IsNullOrEmpty(result.Error)) throw new InvalidOperationException("Addressables build failed: " + result?.Error);
            var reportFiles = Directory.GetFiles(Addressables.BuildReportPath, "buildlayout_*.json").Except(beforeReports).OrderByDescending(File.GetLastWriteTimeUtc).ToArray();
            if (reportFiles.Length == 0) throw new InvalidOperationException("Build succeeded but no fresh Build Layout was found.");
            string layoutPath = reportFiles[0];
            var layout = BuildLayout.Open(layoutPath, true, true);
            if (layout == null) throw new InvalidOperationException("Cannot read official Build Layout.");
            var activeBundles = new List<FileRecord>();
            try
            {
                foreach (var group in layout.Groups)
                foreach (var bundle in group.Bundles) activeBundles.Add(BundleFile(r, bundle, group.Name));
                foreach (var bundle in layout.BuiltInBundles) activeBundles.Add(BundleFile(r, bundle, "built-in"));
            }
            finally { layout.Close(); }
            // Source paths are never published; state and reports are outside publication/.
            var publication = Directory.GetFiles(Work(r), "*", SearchOption.AllDirectories)
                .Where(f => f.EndsWith(".bundle", StringComparison.OrdinalIgnoreCase) || IsCatalog(f)).ToArray();
            if (!publication.Any(f => IsCatalog(f) && (f.EndsWith(".bin") || f.EndsWith(".json"))))
                throw new InvalidOperationException("No .bin/.json remote catalog was generated.");
            var records = publication.Select(f => FileInfo(f, Work(r))).ToArray();
            Manifest baseline = update ? LoadJson<Manifest>(Path.Combine(BaseRoot(r), "base/metadata.json")) : null;
            var reused = activeBundles.Where(b => baseline != null && baseline.activeBundles.Any(old => old.path == b.path && old.sha256 == b.sha256)).ToArray();
            var changed = activeBundles.Except(reused).ToArray();
            if (update)
            {
                foreach (var stable in baseline.activeBundles.Where(b => b.group == StableGroup))
                    if (!reused.Any(b => b.path == stable.path)) throw new InvalidOperationException("Stable bundle was not reused: " + stable.path);
                if (!changed.Any(b => b.group == MutableGroup)) throw new InvalidOperationException("Mutable bundle did not change.");
                // Same hash name must always identify identical bytes, even for old files retained in working output.
                foreach (var file in records)
                {
                    var old = baseline.publicationFiles.FirstOrDefault(b => b.path == file.path);
                    if (old != null && file.path.EndsWith(".bundle") && old.sha256 != file.sha256)
                        throw new InvalidOperationException("Immutable bundle filename collision: " + file.path);
                }
            }
            Directory.CreateDirectory(releaseRoot);
            string publicationRoot = Path.Combine(releaseRoot, "publication", "eronya-pilot", r.baseId, "Android");
            foreach (var file in publication) CopyNew(file, Path.Combine(publicationRoot, Relative(Work(r), file)));
            CopyNew(layoutPath, Path.Combine(releaseRoot, "buildlayout.json"));
            string state = update ? originalState : ContentUpdateScript.GetContentStateDataPath(false, settings);
            if (!File.Exists(state)) throw new IOException("Original FULL content state was not found: " + state);
            if (!update)
            {
                CopyNew(state, Path.Combine(BaseRoot(r), "base/addressables_content_state.bin"));
                CopyNew(layoutPath, Path.Combine(BaseRoot(r), "base/buildlayout.json"));
                File.WriteAllText(Path.Combine(BaseRoot(r), "base/addressables_content_state.bin.sha256"), Sha(state) + "  addressables_content_state.bin\n", new UTF8Encoding(false));
            }
            var manifest = new Manifest {
                baseId = r.baseId, releaseId = release, origin = r.origin, remoteLoadPath = Remote(r), utc = DateTime.UtcNow.ToString("o"),
                unityVersion = Application.unityVersion, addressablesVersion = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(AddressableAssetSettings).Assembly)?.version,
                isUpdate = update, stateSha256 = Sha(state), stateArchive = "base/addressables_content_state.bin", layoutArchive = "buildlayout.json", buildSeconds = result.Duration,
                publicationFiles = records, activeBundles = activeBundles.ToArray(), sources = Sources(), bundleBytes = activeBundles.Sum(b => b.bytes),
                builtInBundleBytes = activeBundles.Where(b => b.group == "built-in").Sum(b => b.bytes),
                reusedBundles = reused.Select(b => b.path).ToArray(), newBundles = changed.Select(b => b.path).ToArray(),
                reusedBundleBytes = reused.Sum(b => b.bytes), newBundleBytes = changed.Sum(b => b.bytes)
            };
            WriteJson(Path.Combine(releaseRoot, "metadata.json"), manifest);
            if (!update) WriteJson(Path.Combine(BaseRoot(r), "base/metadata.json"), manifest);
            Debug.Log("ERONYA_PILOT_BUILD " + releaseRoot + " newBytes=" + manifest.newBundleBytes + " reusedBytes=" + manifest.reusedBundleBytes + " builtInBytes=" + manifest.builtInBundleBytes);
        }

        static AddressableAssetGroup Group(AddressableAssetSettings settings, string name, bool isStatic)
        {
            var group = settings.FindGroup(name) ?? settings.CreateGroup(name, false, false, false, null, typeof(BundledAssetGroupSchema), typeof(ContentUpdateGroupSchema));
            var schema = group.GetSchema<BundledAssetGroupSchema>();
            schema.BuildPath.SetVariableByName(settings, AddressableAssetSettings.kRemoteBuildPath);
            schema.LoadPath.SetVariableByName(settings, AddressableAssetSettings.kRemoteLoadPath);
            schema.BundleMode = BundledAssetGroupSchema.BundlePackingMode.PackTogether;
            schema.BundleNaming = BundledAssetGroupSchema.BundleNamingStyle.AppendHash;
            schema.IncludeInBuild = true; schema.UseAssetBundleCache = true; schema.UseAssetBundleCrc = true;
            group.GetSchema<ContentUpdateGroupSchema>().StaticContent = isStatic;
            EditorUtility.SetDirty(group); EditorUtility.SetDirty(schema);
            return group;
        }
        static void Entry(AddressableAssetSettings s, AddressableAssetGroup g, string path, string address)
        {
            string guid = AssetDatabase.AssetPathToGUID(path);
            if (string.IsNullOrEmpty(guid) || path.ToLowerInvariant().Contains("/resources/")) throw new ArgumentException("Pilot entry must exist outside Resources: " + path);
            var entry = s.CreateOrMoveEntry(guid, g); entry.address = address; entry.SetLabel(Label, true, true);
        }
        static void RequireSprite(string path)
        {
            if (AssetDatabase.LoadAssetAtPath<Sprite>(path) == null) throw new InvalidOperationException("Expected imported Sprite at " + path + "; importer is not modified automatically.");
        }
        static void SetProfile(AddressableAssetSettings s, string name, string value)
        {
            s.profileSettings.SetValue(s.activeProfileId, name, value.Replace('\\', '/'));
        }
        static AddressableAssetSettings RequireConfigured(Request r)
        {
            RequireAndroid(); var s = AssetDatabase.LoadAssetAtPath<AddressableAssetSettings>(SettingsPath);
            if (s == null || AddressableAssetSettingsDefaultObject.Settings != s) throw new InvalidOperationException("Call Configure explicitly before building this pilot.");
            if (!s.BuildRemoteCatalog || s.OverridePlayerVersion != r.baseId || s.RemoteCatalogLoadPath.GetValue(s) != Remote(r) ||
                Path.GetFullPath(s.RemoteCatalogBuildPath.GetValue(s)) != Path.GetFullPath(Work(r)) || !(s.ActivePlayerDataBuilder is BuildScriptPackedMode) ||
                s.BuildAddressablesWithPlayerBuild != AddressableAssetSettings.PlayerBuildOption.DoNotBuildWithPlayer)
                throw new InvalidOperationException("Pilot settings differ from this request. Configure a new base explicitly; build methods never repair configuration silently.");
            if (s.groups.Any(g => g != null && g.entries.Count > 0 && g.Name != StableGroup && g.Name != MutableGroup))
                throw new InvalidOperationException("Unexpected addressable entries outside the isolated pilot groups.");
            foreach (string name in new[] { StableGroup, MutableGroup })
            {
                var g = s.FindGroup(name); var schema = g?.GetSchema<BundledAssetGroupSchema>();
                if (schema == null || !schema.IncludeInBuild || schema.BundleNaming != BundledAssetGroupSchema.BundleNamingStyle.AppendHash ||
                    schema.BundleMode != BundledAssetGroupSchema.BundlePackingMode.PackTogether ||
                    Path.GetFullPath(schema.BuildPath.GetValue(s)) != Path.GetFullPath(Work(r)) || schema.LoadPath.GetValue(s) != Remote(r) ||
                    g.GetSchema<ContentUpdateGroupSchema>() == null || g.GetSchema<ContentUpdateGroupSchema>().StaticContent != (name == StableGroup))
                    throw new InvalidOperationException("Pilot group schema differs: " + name);
                var expected = name == StableGroup ? new[] { NaturalisPath } : new[] { GeotharPath, MaterialPath };
                if (!g.entries.Select(e => e.AssetPath).OrderBy(p => p).SequenceEqual(expected.OrderBy(p => p)) || g.entries.Any(e => !e.labels.Contains(Label)))
                    throw new InvalidOperationException("Pilot entries/labels differ: " + name);
            }
            return s;
        }
        static SourceRecord[] Sources()
        {
            var rawExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".wav", ".mp3", ".ogg", ".ttf", ".otf", ".txt", ".json", ".csv", ".bytes", ".meta" };
            var roots = AssetDatabase.GetAllAssetPaths().Where(p => p.IndexOf("/resources/", StringComparison.OrdinalIgnoreCase) >= 0 && !AssetDatabase.IsValidFolder(p) && !rawExtensions.Contains(Path.GetExtension(p))).ToArray();
            var references = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var path in new[] { NaturalisPath, GeotharPath, MaterialPath }) references[path] = new List<string>();
            foreach (string root in roots)
            foreach (string dep in AssetDatabase.GetDependencies(root, true))
                if (references.TryGetValue(dep, out var refs)) refs.Add(root);
            return new[] { NaturalisPath, GeotharPath, MaterialPath }.Select(path => new SourceRecord {
                path = path, guid = AssetDatabase.AssetPathToGUID(path), sourceSha256 = Sha(path), metaSha256 = Sha(path + ".meta"),
                dependencyHash = AssetDatabase.GetAssetDependencyHash(path).ToString(), sourceBytes = new System.IO.FileInfo(path).Length,
                resourcesRoots = references[path].Distinct().ToArray()
            }).ToArray();
        }
        static FileRecord BundleFile(Request r, BuildLayout.Bundle bundle, string group)
        {
            string name = Path.GetFileName(bundle.Name);
            string[] matches = Directory.GetFiles(Work(r), name, SearchOption.AllDirectories);
            if (matches.Length != 1) throw new IOException("Expected exactly one remote bundle for " + group + ": " + bundle.Name);
            var record = FileInfo(matches[0], Work(r)); record.group = group;
            if (checked((ulong)record.bytes) != bundle.FileSize) throw new IOException("Build Layout size differs: " + name);
            return record;
        }
        static FileRecord FileInfo(string file, string root) => new FileRecord { path = Relative(root, file), sha256 = Sha(file), bytes = new System.IO.FileInfo(file).Length };
        static bool IsCatalog(string file) => Path.GetFileName(file).StartsWith("catalog_", StringComparison.OrdinalIgnoreCase) && (file.EndsWith(".bin") || file.EndsWith(".json") || file.EndsWith(".hash"));
        static Request Read(string file)
        {
            if (string.IsNullOrEmpty(file)) throw new ArgumentException("A JSON request path is required.");
            var r = LoadJson<Request>(file); SafeId(r.baseId); SafeId(r.releaseId);
            if (!Uri.TryCreate(r.origin, UriKind.Absolute, out var uri) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment) ||
                !string.IsNullOrEmpty(uri.UserInfo) || !(uri.Scheme == "https" || (uri.Scheme == "http" && uri.IsLoopback)))
                throw new ArgumentException("origin must be stable HTTPS, or HTTP loopback for controlled QA; no credentials/query/fragment.");
            r.origin = r.origin.TrimEnd('/');
            string artifact = Path.GetFullPath(Path.IsPathRooted(r.artifactRoot) ? r.artifactRoot : Path.Combine(ProjectRoot, r.artifactRoot));
            if (artifact.StartsWith(Path.GetFullPath(Application.dataPath) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || artifact == Path.GetFullPath(Application.dataPath))
                throw new ArgumentException("Archive must be outside Assets and outside published objects.");
            r.artifactRoot = artifact; return r;
        }
        static T LoadJson<T>(string file) => JsonUtility.FromJson<T>(File.ReadAllText(file));
        static void SafeId(string id) { if (string.IsNullOrEmpty(id) || !Regex.IsMatch(id, "^[a-zA-Z0-9][a-zA-Z0-9_-]{0,79}$")) throw new ArgumentException("Invalid baseId/releaseId."); }
        static void RequireAndroid() { if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android) throw new InvalidOperationException("Switch active build target to Android explicitly first. No implicit platform switch."); }
        static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        static string BaseRoot(Request r) => Path.Combine(r.artifactRoot, r.baseId, "Android");
        static string WorkRelative(Request r) => "Library/EronyaPilot/" + r.baseId + "/Android/output";
        static string Work(Request r) => Path.Combine(ProjectRoot, WorkRelative(r)).Replace('\\', '/');
        static string Remote(Request r) => r.origin + "/eronya-pilot/" + r.baseId + "/Android";
        static string Relative(string root, string file) => file.Substring(root.TrimEnd('/', '\\').Length + 1).Replace('\\', '/');
        static string Sha(string file) { using (var hash = SHA256.Create()) using (var stream = File.OpenRead(file)) return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "").ToLowerInvariant(); }
        static void SavePilotAssets()
        {
            foreach (string guid in AssetDatabase.FindAssets("", new[] { "Assets/EronyaPilot" }))
            {
                var asset = AssetDatabase.LoadMainAssetAtPath(AssetDatabase.GUIDToAssetPath(guid));
                if (asset != null) AssetDatabase.SaveAssetIfDirty(asset);
            }
        }
        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent); AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
        static void CopyNew(string source, string target) { Directory.CreateDirectory(Path.GetDirectoryName(target)); File.Copy(source, target, false); }
        static void WriteJson(string file, object data) { Directory.CreateDirectory(Path.GetDirectoryName(file)); File.WriteAllText(file, JsonUtility.ToJson(data, true), new UTF8Encoding(false)); }
    }

    // Addressables 2.8.1 internally calls SaveAssets. Preserve every unrelated
    // dirty asset/scene by filtering that global save, only during our commands.
    // The finally/Dispose path restores normal editor saving even after errors.
    public sealed class EronyaPilotSaveGuard : AssetModificationProcessor
    {
        static int depth;
        static readonly HashSet<string> blocked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public static IDisposable Enter(string command) => new SaveScope(command);

        static string[] OnWillSaveAssets(string[] paths)
        {
            if (depth == 0) return paths;
            return paths.Where(path => {
                bool allow = Allows(path);
                if (!allow) blocked.Add(path);
                return allow;
            }).ToArray();
        }

        internal static bool Allows(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string p = path.Replace('\\', '/');
            if (p.Split('/').Any(part => part == "." || part == "..")) return false;
            return (p.StartsWith("Assets/EronyaPilot/Addressables/", StringComparison.OrdinalIgnoreCase) &&
                    (p.EndsWith(".asset", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))) ||
                p.Equals("Assets/EronyaPilot", StringComparison.OrdinalIgnoreCase) ||
                p.Equals("Assets/EronyaPilot/Addressables", StringComparison.OrdinalIgnoreCase) ||
                p.Equals("Assets/EronyaPilot/RevisionTint.mat", StringComparison.OrdinalIgnoreCase) ||
                p.Equals("Assets/EronyaPilot/RevisionTint.mat.meta", StringComparison.OrdinalIgnoreCase) ||
                p.Equals("Assets/AddressableAssetsData", StringComparison.OrdinalIgnoreCase) ||
                p.Equals("Assets/AddressableAssetsData/DefaultObject.asset", StringComparison.OrdinalIgnoreCase) ||
                p.Equals("Assets/AddressableAssetsData/DefaultObject.asset.meta", StringComparison.OrdinalIgnoreCase) ||
                p.Equals("ProjectSettings/EditorBuildSettings.asset", StringComparison.OrdinalIgnoreCase);
        }

        sealed class SaveScope : IDisposable
        {
            readonly string command;
            bool disposed;
            public SaveScope(string command)
            {
                this.command = command;
                if (depth == 0) blocked.Clear();
                depth++;
            }
            public void Dispose()
            {
                if (disposed) return;
                disposed = true; depth--;
                if (depth == 0)
                    Debug.Log("ERONYA_PILOT_SAVE_GUARD " + command + " blocked=" + blocked.Count + " paths=" + string.Join(" | ", blocked.OrderBy(p => p)));
            }
        }
    }
}
