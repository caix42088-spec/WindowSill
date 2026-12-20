using Microsoft.Win32;
namespace WindowSill;

static class LoginStartup {
    const string Key=@"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Name="窗沿 · WindowSill";
    static string Exe=>Path.Combine(AppContext.BaseDirectory,"WindowSill.exe");
    static string Command=>$"\"{Exe}\" --autostart";

    // Read the actual per-user entry rather than duplicating it in prefs.
    public static bool? Enabled {
        get {
            try {
                using var key=Registry.CurrentUser.OpenSubKey(Key);
                var value=key?.GetValue(Name,null,RegistryValueOptions.DoNotExpandEnvironmentNames);
                if(value==null)return false;
                if(value is string line&&StringComparer.OrdinalIgnoreCase.Equals(line,Command))return true;
                return null; // A different install owns the same name.
            }catch(Exception e) when(e is IOException or UnauthorizedAccessException or System.Security.SecurityException){return null;}
        }
    }
    public static void Set(bool enable){
        var current=Enabled;
        if(current==null)throw new InvalidOperationException("无法读取启动项或同名项已由另一份程序使用。");
        if(current==enable)return;
        using var key=Registry.CurrentUser.CreateSubKey(Key);
        if(enable){
            if(!File.Exists(Exe))throw new FileNotFoundException("找不到 WindowSill.exe");
            if(Command.Length>260)throw new InvalidOperationException("路径过长，请将桌宠移到更短的路径。");
            key.SetValue(Name,Command,RegistryValueKind.String);
        }else key.DeleteValue(Name,false);
        if(Enabled!=enable)throw new IOException("Windows 没有保存启动设置。");
    }
}
