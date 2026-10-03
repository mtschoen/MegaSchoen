using System.Reflection;
using System.Runtime.InteropServices;

namespace DisplayManager.Core.Tests;

[TestClass]
public sealed class NativeExportTests
{
    [TestMethod]
    public void EveryManagedNativeImportResolves()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("Requires the Windows native build.");
            return;
        }

        var path = Environment.GetEnvironmentVariable("MEGASCHOEN_NATIVE_TEST_DLL");
        Assert.IsFalse(string.IsNullOrWhiteSpace(path),
            "Set MEGASCHOEN_NATIVE_TEST_DLL to this build's native DLL.");
        Assert.IsTrue(Path.IsPathFullyQualified(path!));
        Assert.IsTrue(File.Exists(path), $"Native artifact not found: {path}");
        var imports = new HashSet<string>(StringComparer.Ordinal);
        foreach (var type in typeof(DisplayManager).Assembly.GetTypes())
        {
            foreach (var method in type.GetMethods(BindingFlags.Public |
                BindingFlags.NonPublic | BindingFlags.Static |
                BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                var dllImport = method.GetCustomAttribute<DllImportAttribute>();
                var libraryImport = method.GetCustomAttribute<LibraryImportAttribute>();
                if (dllImport is not null && IsDisplayLibrary(dllImport.Value))
                {
                    imports.Add(string.IsNullOrEmpty(dllImport.EntryPoint)
                        ? method.Name : dllImport.EntryPoint);
                }
                if (libraryImport is not null && IsDisplayLibrary(libraryImport.LibraryName))
                {
                    imports.Add(string.IsNullOrEmpty(libraryImport.EntryPoint)
                        ? method.Name : libraryImport.EntryPoint);
                }
            }
        }
        Assert.IsNotEmpty(imports, "Reflection discovered no native imports.");
        Assert.Contains("GetSupportedModesJson", imports);
        var handle = NativeLibrary.Load(path!);
        try
        {
            var missing = imports.Where(name =>
                !NativeLibrary.TryGetExport(handle, name, out _)).ToArray();
            Assert.IsEmpty(missing,
                $"Missing exports in {path}: {string.Join(", ", missing)}");
        }
        finally
        {
            NativeLibrary.Free(handle);
        }
    }

    static bool IsDisplayLibrary(string name) =>
        string.Equals(Path.GetFileNameWithoutExtension(name),
            "DisplayManagerNative", StringComparison.OrdinalIgnoreCase);
}
