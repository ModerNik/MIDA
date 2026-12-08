using System.Diagnostics;
using Arithmic;

namespace Tiger.Exporters;

// Runs Blender in the background with the Tiger Importer addon to turn an export folder into a .blend
public static class BlenderImport
{
    // Loads the addon from a folder (repo root or the package itself), imports every *_info.cfg, saves the .blend
    private const string Script = """
import bpy, sys, os, importlib

export_dir, addon_dir, blend_out = sys.argv[sys.argv.index("--") + 1:]

def find_package(path):
    if os.path.isfile(os.path.join(path, "__init__.py")):
        return path
    for sub in sorted(os.listdir(path)):
        if os.path.isfile(os.path.join(path, sub, "__init__.py")):
            return os.path.join(path, sub)
    raise SystemExit(f"No addon package (__init__.py) in {path}")

bpy.ops.wm.read_homefile(use_empty=True)
package = os.path.normpath(find_package(addon_dir))
sys.path.insert(0, os.path.dirname(package))
importlib.import_module(os.path.basename(package)).register()

cfgs = sorted(f for f in os.listdir(export_dir) if f.endswith("_info.cfg"))
if not cfgs:
    raise SystemExit(f"No _info.cfg files in {export_dir}")

bpy.ops.destiny.importer(filepath=os.path.join(export_dir, cfgs[0]), files=[{"name": c} for c in cfgs])
bpy.ops.wm.save_as_mainfile(filepath=blend_out)
print(f"MIDA: saved {blend_out}")
""";

    /// <summary>Blocks until Blender exits. Returns true when the .blend was written.</summary>
    public static bool Run(string exportDir, string blendName)
    {
        ConfigSubsystem config = ConfigSubsystem.Get();
        string blender = config.GetBlenderPath();
        string addon = config.GetBlenderAddonPath();
        if (!File.Exists(blender) || !Directory.Exists(addon))
        {
            Log.Error($"Can't build .blend: set the Blender executable and Tiger Importer addon folder in Settings (Blender '{blender}', addon '{addon}')");
            return false;
        }

        string blendOut = Path.GetFullPath(Path.Combine(exportDir, $"{blendName}.blend"));
        string scriptPath = Path.Combine(Path.GetTempPath(), "mida_blender_import.py");
        File.WriteAllText(scriptPath, Script);

        var psi = new ProcessStartInfo(blender)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (string arg in new[] { "-b", "--factory-startup", "--python-exit-code", "1", "--python", scriptPath, "--", Path.GetFullPath(exportDir), addon, blendOut })
            psi.ArgumentList.Add(arg);

        Log.Info($"Building {blendOut} with Blender");
        using Process process = Process.Start(psi);
        process.OutputDataReceived += (_, e) => { if (e.Data != null) Log.Verbose($"[Blender] {e.Data}"); };
        process.ErrorDataReceived += (_, e) => { if (e.Data != null) Log.Warning($"[Blender] {e.Data}"); };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        process.WaitForExit();

        bool ok = process.ExitCode == 0 && File.Exists(blendOut);
        if (ok)
            Log.Info($"Saved {blendOut}");
        else
            Log.Error($"Blender import failed for {exportDir} (exit code {process.ExitCode}), see the [Blender] lines in the log");
        return ok;
    }
}
