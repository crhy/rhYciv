using System.Reflection;

namespace RhYciv.Android;

/// <summary>
/// The entry point the native activity calls (jni/rhyciv_main.c). On Android the
/// interface assemblies live inside the app package rather than beside an
/// executable, so <c>Helpers.LoadInterfaces</c>' directory scan finds nothing;
/// loading them here puts them in the loaded-assembly set its fallback walks.
/// </summary>
public static class Entry
{
    public static int Run()
    {
        foreach (var name in new[] { "UI.Classic", "UI.Compact", "UI.CompatAlternate" })
        {
            try
            {
                Assembly.Load(name);
            }
            catch (Exception e)
            {
                Console.Error.WriteLine($"rhyciv: could not preload interface assembly {name}: {e.Message}");
            }
        }

        return RaylibUI.Program.Main(null);
    }
}