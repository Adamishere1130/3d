// 专门连接 Unity、CSV、Python 和 ONNX。只在编辑器内调用本工程的脚本。
#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using UnityEditor;
using UnityEngine;
using Unity.InferenceEngine;
using Debug = UnityEngine.Debug;

[InitializeOnLoad]
internal static class TrainingBridge
{
    // 源码可在 Unity 的 Project 窗口中打开。依赖和训练结果留在项目根目录下，避免重复导入。
    static readonly string Root = Path.Combine(Application.dataPath, "Code", "Python");
    static readonly string RuntimeFolder = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Python");
    static readonly string Output = Path.Combine(RuntimeFolder, "output");
    static readonly string Candidate = Path.Combine(Output, "PlayerAI.onnx");
    // Unity 的 Project 窗口只显示 Assets 下的文件。对局结束后才导入，避免每一帧都刷新资源。
    static readonly string Rounds = Path.Combine(Application.dataPath, "Data", "DuelRounds");
    const string IndexPath = "Assets/Data/Processed/dataset.json";
    const string AnalysisPath = "Assets/Data/Processed/analysis.json";
    const string ReportPath = "Assets/Data/Processed/report.html";
    const string ModelPath = "Assets/Resources/Models/PlayerAI.onnx";
    const string Key = "FPS.Training.";
    static double nextPoll, due;

    // 从 Project 窗口双击训练源码时直接交给 Unity 选中的 Visual Studio 或 VS Code。
    // 限定在训练目录，其他项目和 Windows 系统的打开方式保持原样。
    [UnityEditor.Callbacks.OnOpenAsset(-100)]
    static bool OpenTrainingFile(EntityId instanceID, int line)
    {
        string path = AssetDatabase.GetAssetPath(EditorUtility.EntityIdToObject(instanceID));
        if (!path.StartsWith("Assets/Code/Python/", StringComparison.Ordinal)) return false;
        string ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext != ".py" && ext != ".md" && ext != ".txt") return false;
        string editor = Unity.CodeEditor.CodeEditor.CurrentEditorInstallation;
        if (!File.Exists(editor)) return false;
        string file = Path.GetFullPath(path);
        string args = Path.GetFileName(editor).Equals("devenv.exe", StringComparison.OrdinalIgnoreCase)
            ? "/Edit \"" + file + "\"" : "--reuse-window --goto \"" + file + ":" + Math.Max(1, line) + "\"";
        try
        {
            using var handle = Process.Start(new ProcessStartInfo(editor, args) { UseShellExecute = false });
            return handle != null;
        }
        catch (Exception e) { Debug.LogWarning("打开训练文件失败 " + e.Message); return false; }
    }

    // 编辑器进入或退出 Play 时会重新加载 C#。SessionState 跨这次切换保存排队标记。
    static TrainingBridge() => EditorApplication.update += Poll;

    [MenuItem("Tools/FPS/Sync rounds and train")]
    public static void Request()
    {
        SessionState.SetBool(Key + "pending", true);
        due = EditorApplication.timeSinceStartup + 1;
    }

    [MenuItem("Tools/FPS/Open training folder")]
    static void ShowFolder() => EditorUtility.RevealInFinder(Path.Combine(Root, "algorithm.py"));

    // 直接在 Unity 里定位到算法脚本，方便从 Project 窗口找到它。
    [MenuItem("Tools/FPS/Select Python algorithm")]
    static void SelectAlgorithm()
    {
        var script = AssetDatabase.LoadMainAssetAtPath("Assets/Code/Python/algorithm.py");
        Selection.activeObject = script;
        EditorGUIUtility.PingObject(script);
    }

    // 合并短时间内连续保存的操作。训练在独立进程执行，所以编辑器仍可使用。
    static void Poll()
    {
        double now = EditorApplication.timeSinceStartup;
        if (now < nextPoll || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        nextPoll = now + .75;
        if (!Directory.Exists(Root)) return;
        try
        {
            // 读取顶层 .py 文件和报告模板的修改时间，避免监视虚拟环境中的大量依赖。
            string stamp = string.Join("|", Directory.GetFiles(Root, "*.py").Append(Path.Combine(Root, "report.html")).OrderBy(x => x)
                .Select(x => Path.GetFileName(x) + File.GetLastWriteTimeUtc(x).Ticks));
            if (stamp != SessionState.GetString(Key + "scripts", ""))
            {
                SessionState.SetString(Key + "scripts", stamp);
                Request();
            }
            if (Busy()) return;
            if (SessionState.GetBool(Key + "pending", false))
            {
                if (now < due) return;
                SessionState.SetBool(Key + "pending", false);
                Launch();
            }
        }
        catch (Exception e) { Debug.LogError("训练同步失败：" + e.Message); }
    }

    // 原文件留在 LocalLow 作为备份。新文件只复制一次，避免重复统计。
    // 打开写入中的 CSV 会遇到共享冲突，等这局结束时再同步。
    static void CollectRounds()
    {
        CollectFolder("SelfPlayRounds");
        CollectFolder("DuelRounds");
    }

    static void CollectFolder(string folder)
    {
        string destination = Path.Combine(Application.dataPath, "Data", folder);
        Directory.CreateDirectory(destination);
        string source = Path.Combine(Application.persistentDataPath, folder);
        if (!Directory.Exists(source)) return;
        foreach (string file in Directory.EnumerateFiles(source, "round_*.csv"))
        {
            string name = Path.GetFileName(file);
            string dest = Path.Combine(destination, name);
            if (File.Exists(dest)) continue;
            string temp = dest + "~"; // Unity 会忽略以波浪号结尾的临时文件。
            try
            {
                using (var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var output = File.Create(temp))
                    input.CopyTo(output);
                File.Move(temp, dest);
                AssetDatabase.ImportAsset("Assets/Data/" + folder + "/" + name);
            }
            catch (IOException e) when ((e.HResult & 65535) == 32)
            {
                // 本局尚未写完，结束时 RoundRecorder 会再次调用 Request。
            }
        }
    }

    // JsonUtility 按字段名匹配 Python 返回的 JSON。命中率按总命中数除以总发数计算。
    [Serializable]
    sealed class Report
    {
        public int games = 0, frames = 0, shots = 0, hits = 0;
        public float accuracy_pct = 0;
    }

    static string ReadReport()
    {
        var report = JsonUtility.FromJson<Report>(File.ReadAllText(IndexPath));
        if (report == null) throw new InvalidDataException("训练清单无法读取。");
        string latest = "";
        if (File.Exists(AnalysisPath))
        {
            var data = JsonUtility.FromJson<Analysis>(File.ReadAllText(AnalysisPath));
            var g = data?.latest;
            if (g != null)
                latest = $"\n最近一局   {g.seconds:F2} 秒，命中 {g.hits}/{g.shots}，移动 {g.distance:F2} 米，换弹 {g.reload_count} 次。";
        }
        return $"共 {report.games} 局，{report.frames} 个可训练帧，命中 {report.hits}/{report.shots}，命中率 {report.accuracy_pct:F2}%" + latest;
    }

    // JsonUtility 按名称读取 Python 输出，完整逐枪数据由本地网页显示。
    [Serializable]
    sealed class Analysis { public LastGame latest = null; }
    [Serializable]
    sealed class LastGame
    {
        public float seconds = 0, distance = 0;
        public int hits = 0, shots = 0, reload_count = 0;
    }

    [MenuItem("Tools/FPS/Open analysis report")]
    static void OpenReport()
    {
        if (File.Exists(ReportPath))
            Application.OpenURL(new Uri(Path.GetFullPath(ReportPath)).AbsoluteUri);
        else Request();
    }

    [MenuItem("Tools/FPS/Show round stats")]
    static void ShowStats()
    {
        string text = File.Exists(IndexPath) ? ReadReport() : "请先运行 Sync rounds and train。";
        if (EditorUtility.DisplayDialog("对局数据", text, "打开复盘报告", "关闭")) OpenReport();
    }

    // 每次启动 Python 前导出真实目录。资源名用作历史 ID，界面标题只用于展示。
    [Serializable]
    sealed class PartInfo
    {
        public string id,title,slot;
        public float fov,reload;
        public int ads,kick,horizontal,rpm,speed,capacity,reloadMs;
        public PartInfo(WeaponAttachment a)
        {
            id=a.name; title=a.title; slot=a.slot;
            fov=a.aimFov; reload=a.reloadDuration;
            ads=a.adsMs; kick=a.recoilPercent; horizontal=a.horizontalPercent;
            rpm=a.rpmDelta; speed=a.speedPercent; capacity=a.capacity; reloadMs=a.reloadMs;
        }
    }
    [Serializable]
    sealed class Catalog
    {
        // 新枪加入 GunProfile 后 Python 自动收到同一份枪型清单。
        public string[] weapons=GunProfile.All.Select(g=>g.Name).ToArray();
        public string[] slots=Loadout.SlotNames;
        public PartInfo[] parts=Loadout.SlotNames.SelectMany(AttachmentSystem.Catalog)
            .Select(a=>new PartInfo(a)).ToArray();
    }

    // 退出 Play 或关闭编辑器时可能没有下一帧。同步落盘后立即启动独立进程。
    // 只用磁盘上的目录和配件清单，避免在场景销毁过程中调用资源导入接口。
    public static void RoundClosed(string source)
    {
        try
        {
            string mode = Path.GetFileName(Path.GetDirectoryName(source));
            string directory = Path.Combine(Application.dataPath, "Data", mode);
            Directory.CreateDirectory(directory);
            string dest = Path.Combine(directory, Path.GetFileName(source));
            if (!File.Exists(dest))
            {
                File.Copy(source, dest + "~", true);
                File.Move(dest + "~", dest);
            }
            Launch(true,mode=="SelfPlayRounds");
        }
        catch (Exception e)
        {
            Debug.LogWarning("原始记录已保存，稍后补同步 " + e.Message);
            Request();
        }
    }

    static void Launch(bool closingRound = false,bool selfPlay = false)
    {
        if (!closingRound) CollectRounds();
        string python = Path.Combine(RuntimeFolder, ".venv", "Scripts", "python.exe");
        if (!File.Exists(python)) throw new FileNotFoundException("请先按 Assets/Code/Python/README.md 安装环境。");
        Directory.CreateDirectory(Output);
        if (!closingRound)
        {
            string catalog = Path.Combine(Output, "duel_parts.json");
            File.WriteAllText(catalog + "~", JsonUtility.ToJson(new Catalog()));
            if (File.Exists(catalog)) File.Replace(catalog + "~", catalog, null);
            else File.Move(catalog + "~", catalog);
        }
        string rounds = Rounds;
        string log = Path.Combine(Output, "last.log");
        // 日志由取得写锁的 Python 进程打开。
        // 只接受本次成功运行生成的模型，不会把旧文件当成新训练结果。
        SessionState.SetString(Key + "before", Stamp());
        var start = new ProcessStartInfo
        {
            FileName = python, WorkingDirectory = Root, UseShellExecute = false, CreateNoWindow = true,
            Arguments = "-B -X utf8 pipeline.py " + (selfPlay?"--self-play ":"") + "--rounds \"" + rounds + "\" --log \"" + log + "\""
        };
        using var process = Process.Start(start);
        SessionState.SetBool(Key+"selfPlay",selfPlay);
        SessionState.SetInt(Key + "pid", process.Id);
    }

    static string Stamp() => File.Exists(Candidate) ? File.GetLastWriteTimeUtc(Candidate).Ticks.ToString() : "";

    // 不阻塞等待。即使中间切换了 Play 模式，仍可以凭进程编号检查是否结束。
    static bool Busy()
    {
        int id = SessionState.GetInt(Key + "pid", 0);
        if (id == 0) return false;
        try
        {
            using var process = Process.GetProcessById(id);
            if (!process.HasExited) return true;
        }
        catch (ArgumentException) { /* 进程已退出，系统回收了编号。 */ }
        SessionState.SetInt(Key + "pid", 0);
        string log = File.ReadAllText(Path.Combine(Output, "last.log")).TrimEnd();
        if (!log.EndsWith("SYNC_OK", StringComparison.Ordinal))
        {
            Debug.LogError("Python 未完成。请检查 Python/output/last.log\n" + log);
            return false;
        }
        if(SessionState.GetBool(Key+"selfPlay",false))
        {
            // 自战直接读磁盘上的原子策略。不要在每局重新导入所有真人报告。
            AssetDatabase.ImportAsset("Assets/Data/Processed/Duel/policy.json");
            return false;
        }
        AssetDatabase.Refresh(ImportAssetOptions.Default);
        AssetDatabase.ImportAsset(IndexPath, ImportAssetOptions.ForceSynchronousImport);
        AssetDatabase.ImportAsset(AnalysisPath, ImportAssetOptions.ForceSynchronousImport);
        AssetDatabase.ImportAsset(ReportPath, ImportAssetOptions.ForceSynchronousImport);
        const string duelPath = "Assets/Data/Processed/Duel/policy.json";
        if (File.Exists(duelPath)) AssetDatabase.ImportAsset(duelPath);
        Debug.Log(ReadReport() + "\n" + log);
        if (Stamp() != "" && Stamp() != SessionState.GetString(Key + "before", "")) ImportModel();
        return false;
    }

    [MenuItem("Tools/FPS/Import trained ONNX")]
    public static void ImportModel()
    {
        if (!File.Exists(Candidate)) { Debug.LogWarning("尚未导出 PlayerAI.onnx。"); return; }
        // 先用独立的临时资源验证形状与一次实际推理，失败时保留正式模型。
        string probe = "Assets/FPSProbe_" + Guid.NewGuid().ToString("N") + ".onnx";
        try
        {
            File.Copy(Candidate, probe);
            AssetDatabase.ImportAsset(probe, ImportAssetOptions.ForceSynchronousImport);
            var asset = AssetDatabase.LoadAssetAtPath<ModelAsset>(probe);
            if (!asset) throw new InvalidDataException("Unity 无法读取 ONNX。");
            using (var test = new PlayerModel(asset))
                test.Predict(new float[PlayerObservation.Count]);
            Directory.CreateDirectory(Path.GetDirectoryName(ModelPath));
            File.Copy(probe, ModelPath, true);
            AssetDatabase.ImportAsset(ModelPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            Debug.Log("模型已验证并导入 " + ModelPath);
        }
        finally { AssetDatabase.DeleteAsset(probe); }
    }
}
#endif
