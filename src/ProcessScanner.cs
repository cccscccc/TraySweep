using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace TraySweep
{
    public class AppGroupInfo
    {
        public string AppKey { get; set; }
        public string DisplayName { get; set; }
        public string Category { get; set; }
        public string MainExePath { get; set; }
        public string PrimaryProcessName { get; set; }
        public List<int> ProcessIds { get; set; }
        public List<string> ProcessNames { get; set; }
        public long WorkingSetBytes { get; set; }
        public long PrivateBytes { get; set; }
        public bool HasVisibleWindow { get; set; }
        public bool IsElevated { get; set; }
        public bool IsDefaultKeep { get; set; }
        public bool IsKept { get; set; }
        public bool IsSystem { get; set; }

        public AppGroupInfo()
        {
            this.AppKey = "";
            this.DisplayName = "";
            this.Category = "普通软件";
            this.MainExePath = "";
            this.PrimaryProcessName = "";
            this.ProcessIds = new List<int>();
            this.ProcessNames = new List<string>();
        }
    }

    internal static class ProcessScanner
    {
        private class ProcCandidate
        {
            public int Pid;
            public string Name;
            public string ExePath;
            public bool HasWindow;
            public bool IsElevated;
            public long WorkingSet;
            public long PrivateMem;
        }

        private static readonly HashSet<string> SystemCoreNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "explorer", "dwm", "csrss", "smss", "wininit", "winlogon", "services", "lsass",
            "svchost", "sihost", "ctfmon", "taskhostw", "runtimebroker", "shellexperiencehost",
            "startmenuexperiencehost", "searchhost", "searchapp", "searchindexer", "textinputhost",
            "systemsettings", "applicationframehost", "conhost", "dllhost", "fontdrvhost",
            "audiodg", "wmiprvse", "spoolsv", "securityhealthsystray", "securityhealthservice",
            "lockapp", "tabtip", "widgetservice", "widgets", "chsime", "msedgewebview2",
            "crossdeviceservice", "phoneexperiencehost", "openconsole", "windowsterminal",
            "powershell", "pwsh", "cmd", "smartscreen", "taskmgr", "backgroundtaskhost",
            "useroobebroker", "wudfhost", "sihclient", "compkgsrv", "msmpeng", "nissrv",
            "sgrmbroker", "system", "idle", "registry", "memory compression", "lsaiso",
            "dashost", "aggreatorhost", "aggregatorhost", "unsecapp", "gamebarpresencewriter",
            "xboxgamebarwidgets", "dataexchangehost", "settingsynchost", "musnotifyicon",
            "tiworker", "trustedinstaller", "msiexec", "mousocoreworker"
        };

        private static readonly Dictionary<string, string> CompanionToGroup = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "steamwebhelper", "steam" },
            { "steamerrorreporter", "steam" },
            { "steamerrorreporter64", "steam" },
            { "wechatappex", "weixin" },
            { "wechataappex", "weixin" },
            { "wechatplayer", "weixin" },
            { "wechatbrowser", "weixin" },
            { "media_container", "quark" },
            { "cloudmusic_reporter", "cloudmusic" },
            { "oplus_remote_ui", "o+connect" },
            { "hyphelper", "hyp" },
            { "dsh-cua-windows", "deepseek harness" },
            { "dsh-tailcat-host", "deepseek harness" },
            { "zeronews", "deepseek harness" },
            { "tabletserver", "huiontablet" },
            { "tabletdriver", "huiontablet" },
            { "gameviewerserver", "gameviewer" },
            { "gameviewerhealthd", "gameviewer" },
            { "language_server", "antigravity" },
            { "palminputguard", "palminputservice" },
            { "wallpaper32", "wallpaper64" },
            { "ui32", "wallpaper64" },
            { "tcls_core", "wegame" },
            { "wegame_env", "wegame" },
            { "rail", "wegame" },
            { "rtsshooksloader64", "rtss" },
            { "encoderserver", "rtss" },
            { "geminicrashpadhandler", "geminiapplauncher" }
        };

        private static readonly Dictionary<string, string> FriendlyNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "qq", "QQ" },
            { "weixin", "微信" },
            { "wechat", "微信" },
            { "msedge", "Microsoft Edge" },
            { "chrome", "Google Chrome" },
            { "firefox", "Firefox 浏览器" },
            { "quark", "夸克网盘" },
            { "cloudmusic", "网易云音乐" },
            { "steam", "Steam" },
            { "wallpaper64", "Wallpaper Engine (动态壁纸)" },
            { "eagle", "Eagle 素材管理" },
            { "sayit", "SayIt" },
            { "o+connect", "O+互联" },
            { "hyp", "米哈游启动器" },
            { "gameviewer", "UU 远程" },
            { "deepseek harness", "DeepSeek Harness" },
            { "antigravity", "Antigravity" },
            { "everything", "Everything 搜索" },
            { "snipaste", "Snipaste 截图" },
            { "idman", "IDM 下载器" },
            { "fancontrol", "FanControl 风扇控制" },
            { "msiafterburner", "MSI Afterburner" },
            { "msi.terminalserver", "MSI 监控服务" },
            { "huiontablet", "绘王数位板驱动" },
            { "hecate", "HECATE 漫步者驱动" },
            { "devicedriver", "SKN 键盘驱动" },
            { "palminputservice", "手心输入法" },
            { "xxyun", "网络代理 (xxyun)" },
            { "mihomo", "Mihomo 代理核心" },
            { "wps", "WPS Office" },
            { "killerintelligencecenter", "Killer 网卡控制中心" },
            { "ravcpl64", "Realtek 声卡控制" },
            { "nvdisplay.container", "NVIDIA 显卡服务" },
            { "nvcontainer", "NVIDIA 显卡服务" },
            { "nvsphelper64", "NVIDIA 辅助服务" },
            { "nvidia overlay", "NVIDIA 悬浮窗覆盖" },
            { "bluetoothaudioautoswitch", "蓝牙音频自动切换" },
            { "cc-switch", "CC Switch" },
            { "geminiapplauncher", "Gemini 桌面启动器" },
            { "python", "Python (AI/脚本环境)" },
            { "pythonw", "Python (AI/脚本环境)" },
            { "node", "Node.js" },
            { "popblock", "火绒弹窗拦截" },
            { "hipstray", "火绒安全" },
            { "hipsdaemon", "火绒安全" },
            { "usysdiag", "火绒安全" },
            { "explorer", "Windows 资源管理器" },
            { "win32-toast-host", "Antigravity 通知服务" },
            { "xboxpcappft", "Xbox 后台服务" },
            { "wegame", "WeGame" },
            { "rtss", "RTSS 帧率监控" },
            { "maxsunsync2", "铭瑄灯效驱动" },
            { "douyin_guard", "抖音后台守护" }
        };

        private static readonly string[] SecurityKeys = new string[]
        {
            "hipstray", "hipsdaemon", "usysdiag", "popblock", "360tray", "360safe", "securityhealthsystray"
        };

        private static readonly string[] DriverKeys = new string[]
        {
            "nvdisplay.container", "nvcontainer", "nvsphelper64", "ravcpl64",
            "killerintelligencecenter", "fancontrol", "msiafterburner", "msi.terminalserver",
            "huiontablet", "devicedriver", "bluetoothaudioautoswitch", "hecate", "rtkauduservice64",
            "rtss", "maxsunsync2"
        };

        private static readonly string[] InputMethodKeys = new string[]
        {
            "palminputservice", "sogoucloud", "sgtool", "baiduime", "wetype_server"
        };

        private static readonly string[] NetworkProxyKeys = new string[]
        {
            "xxyun", "mihomo", "clash", "clash-verge", "flclash", "v2rayn", "sing-box", "shadowsocks"
        };

        private static readonly string[] AiDevKeys = new string[]
        {
            "antigravity", "python", "pythonw", "ollama", "lmstudio", "node", "code",
            "win32-toast-host", "cc-switch", "geminiapplauncher", "gdrive"
        };

        private static readonly string[] HelperKeywords = new string[]
        {
            "helper", "crashpad", "reporter", "daemon", "server", "service", "health",
            "container", "webview", "updater", "guard", "broker", "host", "agent",
            "tailcat", "cua-windows", "zeronews", "language_server", "remote_ui", "7z"
        };

        private static readonly HashSet<string> GenericDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "windows", "system32", "syswow64", "windowsapps", "program files", "program files (x86)",
            "common files", "microsoft", "google", "nvidia corporation", "realtek", "intel", "amd",
            "nodejs", "python", "uv", "bin", "programs", "local", "roaming", "appdata", "users",
            "soft", "game", "games", "ai", "steamapps", "common", "steamlibrary", ".gemini", "plugins"
        };

        private static readonly HashSet<string> GenericDescriptions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "application", "host process", "runtime", "helper", "chromium", "electron"
        };

        public static List<AppGroupInfo> Scan(AppConfig config)
        {
            if (config == null) config = new AppConfig();

            int currentPid = Process.GetCurrentProcess().Id;
            int currentSessionId = Process.GetCurrentProcess().SessionId;

            Dictionary<string, List<ProcCandidate>> groups = new Dictionary<string, List<ProcCandidate>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, bool> groupIsSystem = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

            Process[] allProcs = Process.GetProcesses();
            for (int i = 0; i < allProcs.Length; i++)
            {
                Process p = allProcs[i];
                try
                {
                    if (p.Id == currentPid || p.SessionId != currentSessionId)
                    {
                        continue;
                    }

                    string procName = p.ProcessName;
                    if (string.IsNullOrEmpty(procName))
                    {
                        continue;
                    }

                    string exePath = NativeMethods.GetProcessImagePath(p.Id);
                    if (string.IsNullOrEmpty(exePath))
                    {
                        try
                        {
                            if (p.MainModule != null)
                            {
                                exePath = p.MainModule.FileName;
                            }
                        }
                        catch
                        {
                        }
                    }

                    bool isSys = IsSystemProcess(procName, exePath);
                    if (isSys && !config.ShowSystemProcesses)
                    {
                        continue;
                    }

                    long ws = 0;
                    long pm = 0;
                    bool hasWin = false;
                    try { ws = p.WorkingSet64; } catch { }
                    try { pm = p.PrivateMemorySize64; } catch { }
                    try { hasWin = p.MainWindowHandle != IntPtr.Zero; } catch { }

                    bool isElevated = NativeMethods.IsProcessAccessDeniedForTerminate(p.Id);

                    string appKey = ResolveGroupKey(procName, exePath);
                    if (string.IsNullOrEmpty(appKey))
                    {
                        appKey = procName.ToLowerInvariant();
                    }

                    if (!groups.ContainsKey(appKey))
                    {
                        groups[appKey] = new List<ProcCandidate>();
                        groupIsSystem[appKey] = isSys;
                    }
                    else if (!isSys)
                    {
                        groupIsSystem[appKey] = false;
                    }

                    ProcCandidate cand = new ProcCandidate();
                    cand.Pid = p.Id;
                    cand.Name = procName;
                    cand.ExePath = exePath != null ? exePath : "";
                    cand.HasWindow = hasWin;
                    cand.IsElevated = isElevated;
                    cand.WorkingSet = ws;
                    cand.PrivateMem = pm;
                    groups[appKey].Add(cand);
                }
                catch
                {
                }
                finally
                {
                    try { p.Dispose(); } catch { }
                }
            }

            List<AppGroupInfo> result = new List<AppGroupInfo>();
            foreach (KeyValuePair<string, List<ProcCandidate>> kv in groups)
            {
                string appKey = kv.Key;
                List<ProcCandidate> cands = kv.Value;
                if (cands.Count == 0) continue;

                AppGroupInfo info = new AppGroupInfo();
                info.AppKey = appKey;
                info.IsSystem = groupIsSystem[appKey];

                long totalWs = 0;
                long totalPm = 0;
                bool anyWin = false;
                bool anyElevated = false;
                HashSet<string> distinctNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                for (int i = 0; i < cands.Count; i++)
                {
                    ProcCandidate c = cands[i];
                    totalWs += c.WorkingSet;
                    totalPm += c.PrivateMem;
                    if (c.HasWindow) anyWin = true;
                    if (c.IsElevated) anyElevated = true;
                    info.ProcessIds.Add(c.Pid);
                    if (distinctNames.Add(c.Name))
                    {
                        info.ProcessNames.Add(c.Name);
                    }
                }

                info.WorkingSetBytes = totalWs;
                info.PrivateBytes = totalPm;
                info.HasVisibleWindow = anyWin;
                info.IsElevated = anyElevated;

                ProcCandidate bestLauncher = SelectBestLaunchCandidate(appKey, cands);
                info.MainExePath = bestLauncher != null ? bestLauncher.ExePath : "";
                info.PrimaryProcessName = bestLauncher != null ? bestLauncher.Name : cands[0].Name;

                info.DisplayName = ResolveDisplayName(appKey, info.PrimaryProcessName, info.MainExePath);
                string category;
                bool defaultKeep;
                ClassifyApp(appKey, info.MainExePath, info.IsSystem, out category, out defaultKeep);
                info.Category = category;
                info.IsDefaultKeep = defaultKeep;

                if (config.ContainsKey(config.KeepKeys, appKey))
                {
                    info.IsKept = true;
                }
                else if (config.ContainsKey(config.CleanKeys, appKey))
                {
                    info.IsKept = false;
                }
                else
                {
                    info.IsKept = defaultKeep;
                }

                result.Add(info);
            }

            result.Sort(delegate(AppGroupInfo a, AppGroupInfo b)
            {
                return b.WorkingSetBytes.CompareTo(a.WorkingSetBytes);
            });

            return result;
        }

        private static bool IsSystemProcess(string procName, string exePath)
        {
            if (SystemCoreNames.Contains(procName))
            {
                return true;
            }
            if (!string.IsNullOrEmpty(exePath))
            {
                string lower = exePath.ToLowerInvariant();
                if (lower.StartsWith(@"c:\windows\system32\") ||
                    lower.StartsWith(@"c:\windows\syswow64\") ||
                    lower.StartsWith(@"c:\windows\systemapps\") ||
                    lower.StartsWith(@"c:\windows\immersivecontrolpanel\") ||
                    lower.StartsWith(@"c:\windows\winsxs\") ||
                    lower == @"c:\windows\explorer.exe")
                {
                    return true;
                }
            }
            return false;
        }

        private static string ResolveGroupKey(string procName, string exePath)
        {
            string lowerName = procName.ToLowerInvariant();
            string lowerPath = exePath != null ? exePath.ToLowerInvariant() : "";

            // Special path-aware mappings first
            if (lowerName == "mihomo" && lowerPath.Contains("xxyun"))
            {
                return "xxyun";
            }
            if (lowerName == "identity_helper" && lowerPath.Contains(@"microsoft\edge"))
            {
                return "msedge";
            }
            if (lowerName == "7z" && lowerPath.Contains("hecate"))
            {
                return "hecate";
            }
            if (lowerName == "crashpad_handler")
            {
                string inferred = InferParentAppKeyFromPath(exePath);
                if (!string.IsNullOrEmpty(inferred))
                {
                    return inferred;
                }
            }
            if (lowerName.StartsWith("gdrive-"))
            {
                return "gdrive";
            }

            string mapped;
            if (CompanionToGroup.TryGetValue(lowerName, out mapped))
            {
                return mapped;
            }

            // Avoid merging unrelated runtimes / system apps / .gemini plugin bins
            if (!string.IsNullOrEmpty(lowerPath))
            {
                if (lowerPath.Contains(@"\.gemini\") ||
                    lowerPath.Contains(@"\uv\python\") ||
                    lowerPath.Contains(@"\nodejs\") ||
                    lowerPath.Contains(@"\windowsapps\"))
                {
                    return lowerName;
                }

                // Special known multi-binary app roots
                if (lowerPath.Contains(@"\deepseek harness\") || lowerPath.Contains(@"\ai\dsh\") || lowerPath.Contains(@"\.dsh\"))
                {
                    return "deepseek harness";
                }
                if (lowerPath.Contains(@"\wegame\"))
                {
                    return "wegame";
                }
                if (lowerPath.Contains(@"\rivatuner statistics server\"))
                {
                    return "rtss";
                }
                if (lowerPath.Contains(@"\google\gemini\"))
                {
                    return "geminiapplauncher";
                }
                if (lowerPath.Contains(@"\oppo connect\"))
                {
                    return "o+connect";
                }
                if (lowerPath.Contains(@"\huiontablet\"))
                {
                    return "huiontablet";
                }
                if (lowerPath.Contains(@"\wallpaper_engine\"))
                {
                    return "wallpaper64";
                }
                if (lowerPath.Contains(@"\xxyun\"))
                {
                    return "xxyun";
                }
                if (lowerPath.Contains(@"\gameviewer\"))
                {
                    return "gameviewer";
                }
                if (lowerPath.Contains(@"\antigravity\"))
                {
                    return "antigravity";
                }
                if (lowerPath.Contains(@"\palminput\"))
                {
                    return "palminputservice";
                }
                if (lowerPath.Contains(@"\tencent\xwechat\") || lowerPath.Contains(@"\weixin\"))
                {
                    return "weixin";
                }
                if (lowerPath.Contains(@"\nvidia overlay") || lowerName == "nvidia overlay")
                {
                    return "nvidia overlay";
                }
                if (lowerPath.Contains(@"\wps office\"))
                {
                    return "wps";
                }
            }

            return lowerName;
        }

        private static string InferParentAppKeyFromPath(string exePath)
        {
            if (string.IsNullOrEmpty(exePath))
            {
                return null;
            }
            string lower = exePath.ToLowerInvariant();
            if (lower.Contains(@"\weixin\")) return "weixin";
            if (lower.Contains(@"\qq\")) return "qq";
            if (lower.Contains(@"\quark\")) return "quark";
            if (lower.Contains(@"\cloudmusic\")) return "cloudmusic";
            if (lower.Contains(@"\eagle\")) return "eagle";
            if (lower.Contains(@"\antigravity\")) return "antigravity";
            if (lower.Contains(@"\dsh\") || lower.Contains("deepseek")) return "deepseek harness";
            if (lower.Contains(@"\steam\")) return "steam";
            if (lower.Contains(@"\microsoft\edge\")) return "msedge";
            if (lower.Contains(@"\google\chrome\")) return "chrome";

            try
            {
                string[] parts = exePath.Split(new char[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = parts.Length - 2; i >= 1; i--)
                {
                    string seg = parts[i].Trim();
                    if (string.IsNullOrEmpty(seg)) continue;
                    if (GenericDirs.Contains(seg)) continue;
                    if (IsVersionString(seg)) continue;
                    return seg.ToLowerInvariant();
                }
            }
            catch
            {
            }
            return null;
        }

        private static bool IsVersionString(string s)
        {
            int dots = 0;
            int digits = 0;
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                if (ch == '.') dots++;
                else if (ch >= '0' && ch <= '9') digits++;
                else return false;
            }
            return dots >= 1 && digits >= 1;
        }

        private static ProcCandidate SelectBestLaunchCandidate(string appKey, List<ProcCandidate> cands)
        {
            ProcCandidate best = null;
            int bestScore = int.MinValue;

            for (int i = 0; i < cands.Count; i++)
            {
                ProcCandidate c = cands[i];
                bool hasPath = !string.IsNullOrEmpty(c.ExePath);
                bool exists = false;
                string fileNameNoExt = c.Name;
                int depth = 20;

                if (hasPath)
                {
                    try
                    {
                        exists = File.Exists(c.ExePath);
                        fileNameNoExt = Path.GetFileNameWithoutExtension(c.ExePath);
                        depth = c.ExePath.Split('\\').Length;
                    }
                    catch
                    {
                    }
                }

                int score = 0;
                if (exists) score += 400;
                else if (hasPath) score += 100;

                string lowerFile = fileNameNoExt.ToLowerInvariant();
                string lowerKey = appKey.ToLowerInvariant();

                if (lowerFile == lowerKey)
                {
                    score += 1000;
                }
                else if (lowerKey == "weixin" && lowerFile == "weixin")
                {
                    score += 1000;
                }
                else if (lowerKey == "o+connect" && lowerFile == "o+connect")
                {
                    score += 1000;
                }
                else if (lowerKey == "deepseek harness" && lowerFile == "deepseek harness")
                {
                    score += 1000;
                }
                else if (lowerKey == "nvidia overlay" && lowerFile == "nvidia overlay")
                {
                    score += 1000;
                }

                if (c.HasWindow)
                {
                    score += 200;
                }

                bool isExactKey = (lowerFile == lowerKey);
                if (!isExactKey)
                {
                    for (int k = 0; k < HelperKeywords.Length; k++)
                    {
                        if (lowerFile.Contains(HelperKeywords[k]))
                        {
                            score -= 500;
                            break;
                        }
                    }
                }

                score -= depth * 10;

                if (score > bestScore || (score == bestScore && best != null && c.WorkingSet > best.WorkingSet))
                {
                    bestScore = score;
                    best = c;
                }
            }

            // Special fallback: if group only had a helper running, locate the known parent launcher exe on disk
            if (best != null && !string.IsNullOrEmpty(best.ExePath))
            {
                string foundFallback = FindSiblingLauncherIfNeeded(appKey, best.ExePath);
                if (!string.IsNullOrEmpty(foundFallback))
                {
                    ProcCandidate wrapper = new ProcCandidate();
                    wrapper.Pid = best.Pid;
                    wrapper.Name = Path.GetFileNameWithoutExtension(foundFallback);
                    wrapper.ExePath = foundFallback;
                    wrapper.HasWindow = best.HasWindow;
                    wrapper.IsElevated = best.IsElevated;
                    wrapper.WorkingSet = best.WorkingSet;
                    wrapper.PrivateMem = best.PrivateMem;
                    return wrapper;
                }
            }

            return best;
        }

        private static string FindSiblingLauncherIfNeeded(string appKey, string currentExePath)
        {
            try
            {
                string lowerKey = appKey.ToLowerInvariant();
                string lowerFile = Path.GetFileNameWithoutExtension(currentExePath).ToLowerInvariant();

                if (lowerKey == "steam" && lowerFile != "steam")
                {
                    int idx = currentExePath.IndexOf(@"\steam\", StringComparison.OrdinalIgnoreCase);
                    if (idx > 0)
                    {
                        string candidate = currentExePath.Substring(0, idx + 7) + "steam.exe";
                        if (File.Exists(candidate)) return candidate;
                    }
                }
                if (lowerKey == "quark" && lowerFile != "quark")
                {
                    int idx = currentExePath.IndexOf(@"\Quark\", StringComparison.OrdinalIgnoreCase);
                    if (idx > 0)
                    {
                        string candidate = currentExePath.Substring(0, idx + 7) + "quark.exe";
                        if (File.Exists(candidate)) return candidate;
                    }
                }
                if (lowerKey == "weixin" && lowerFile != "weixin")
                {
                    string[] regPaths = new string[]
                    {
                        @"Software\Tencent\Weixin",
                        @"Software\Tencent\WeChat"
                    };
                    for (int r = 0; r < regPaths.Length; r++)
                    {
                        try
                        {
                            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(regPaths[r], false))
                            {
                                if (key != null)
                                {
                                    object installPathObj = key.GetValue("InstallPath");
                                    if (installPathObj != null)
                                    {
                                        string installPath = installPathObj.ToString().Trim();
                                        if (!string.IsNullOrEmpty(installPath))
                                        {
                                            string wxExe = Path.Combine(installPath, "Weixin.exe");
                                            if (File.Exists(wxExe)) return wxExe;
                                            string wcExe = Path.Combine(installPath, "WeChat.exe");
                                            if (File.Exists(wcExe)) return wcExe;
                                        }
                                    }
                                }
                            }
                        }
                        catch
                        {
                        }
                    }

                    string[] stdCandidates = new string[]
                    {
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Tencent\Weixin\Weixin.exe"),
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Tencent\Weixin\Weixin.exe"),
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Tencent\WeChat\WeChat.exe"),
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Tencent\WeChat\WeChat.exe")
                    };
                    for (int s = 0; s < stdCandidates.Length; s++)
                    {
                        if (File.Exists(stdCandidates[s])) return stdCandidates[s];
                    }
                }
                if (lowerKey == "deepseek harness" && lowerFile != "deepseek harness")
                {
                    int idx = currentExePath.IndexOf(@"\dsh\", StringComparison.OrdinalIgnoreCase);
                    if (idx > 0)
                    {
                        string candidate = currentExePath.Substring(0, idx + 5) + "DeepSeek Harness.exe";
                        if (File.Exists(candidate)) return candidate;
                    }
                }
                if (lowerKey == "o+connect" && lowerFile != "o+connect")
                {
                    int idx = currentExePath.IndexOf(@"\Oppo Connect\", StringComparison.OrdinalIgnoreCase);
                    if (idx > 0)
                    {
                        string candidate = currentExePath.Substring(0, idx + 14) + "O+Connect.exe";
                        if (File.Exists(candidate)) return candidate;
                    }
                }
                if (lowerKey == "wegame" && lowerFile != "wegame")
                {
                    int idx = currentExePath.IndexOf(@"\wegame\", StringComparison.OrdinalIgnoreCase);
                    if (idx > 0)
                    {
                        string candidate = currentExePath.Substring(0, idx + 8) + "wegame.exe";
                        if (File.Exists(candidate)) return candidate;
                    }
                }
            }
            catch
            {
            }
            return null;
        }

        private static string ResolveDisplayName(string appKey, string primaryProcName, string exePath)
        {
            string friendly;
            if (FriendlyNames.TryGetValue(appKey, out friendly))
            {
                return friendly;
            }
            if (!string.IsNullOrEmpty(primaryProcName) && FriendlyNames.TryGetValue(primaryProcName, out friendly))
            {
                return friendly;
            }

            if (!string.IsNullOrEmpty(exePath))
            {
                try
                {
                    if (File.Exists(exePath))
                    {
                        FileVersionInfo fvi = FileVersionInfo.GetVersionInfo(exePath);
                        if (!string.IsNullOrEmpty(fvi.FileDescription))
                        {
                            string desc = fvi.FileDescription.Trim();
                            if (desc.Length >= 2 && desc.Length <= 36 && !GenericDescriptions.Contains(desc))
                            {
                                return desc;
                            }
                        }
                        if (!string.IsNullOrEmpty(fvi.ProductName))
                        {
                            string prod = fvi.ProductName.Trim();
                            if (prod.Length >= 2 && prod.Length <= 36 && !GenericDescriptions.Contains(prod))
                            {
                                return prod;
                            }
                        }
                    }
                }
                catch
                {
                }
            }

            return !string.IsNullOrEmpty(primaryProcName) ? primaryProcName : appKey;
        }

        private static bool ArrayContains(string[] arr, string value)
        {
            for (int i = 0; i < arr.Length; i++)
            {
                if (string.Equals(arr[i], value, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static void ClassifyApp(string appKey, string exePath, bool isSystem, out string category, out bool isDefaultKeep)
        {
            if (isSystem)
            {
                category = "系统组件";
                isDefaultKeep = true;
                return;
            }
            if (ArrayContains(SecurityKeys, appKey))
            {
                category = "安全防护";
                isDefaultKeep = true;
                return;
            }
            if (ArrayContains(DriverKeys, appKey))
            {
                category = "驱动/硬件";
                isDefaultKeep = true;
                return;
            }
            if (ArrayContains(InputMethodKeys, appKey))
            {
                category = "输入法";
                isDefaultKeep = true;
                return;
            }
            if (ArrayContains(NetworkProxyKeys, appKey))
            {
                category = "网络/代理";
                isDefaultKeep = true;
                return;
            }
            if (ArrayContains(AiDevKeys, appKey))
            {
                category = "AI/开发";
                isDefaultKeep = true;
                return;
            }
            if (!string.IsNullOrEmpty(exePath) && exePath.ToLowerInvariant().Contains(@"\.gemini\"))
            {
                category = "AI/开发";
                isDefaultKeep = true;
                return;
            }

            if (string.Equals(appKey, "crashpad_handler", StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(exePath))
            {
                category = "系统组件";
                isDefaultKeep = true;
                return;
            }
            category = "普通软件";
            isDefaultKeep = false;
        }
    }
}
