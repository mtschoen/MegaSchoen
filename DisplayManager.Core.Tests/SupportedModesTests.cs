using System.Text;

namespace DisplayManager.Core.Tests;

[TestClass]
public sealed class SupportedModesTests
{
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void LoaderFailureReturnsEmpty(bool missingExport)
    {
        var result = DisplayManager.GetSupportedModes(10, 20, (_, _, _, _) =>
            throw (missingExport
                ? new EntryPointNotFoundException("missing modes export")
                : new DllNotFoundException("missing display library")));
        Assert.IsEmpty(result);
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(-2)]
    [DataRow(-3)]
    [DataRow(-4)]
    [DataRow(-65537)]
    [DataRow(0)]
    public void NativeFailureReturnsEmpty(int code)
    {
        var result = DisplayManager.GetSupportedModes(10, 20, (_, _, _, _) => code);
        Assert.IsEmpty(result);
    }

    [TestMethod]
    [DataRow("[]")]
    [DataRow("not json")]
    public void EmptyOrMalformedPayloadReturnsEmpty(string json)
    {
        var result = DisplayManager.GetSupportedModes(10, 20,
            (_, _, buffer, _) => Encoding.UTF8.GetBytes(json.AsSpan(), buffer));
        Assert.IsEmpty(result);
    }

    [TestMethod]
    public void PositiveByteCountDecodesModesAndForwardsIdentity()
    {
        var result = DisplayManager.GetSupportedModes(10, 20,
            (manufacturer, product, buffer, size) =>
            {
                Assert.AreEqual(10, manufacturer);
                Assert.AreEqual(20, product);
                Assert.AreEqual(buffer.Length, size);
                return Encoding.UTF8.GetBytes(
                    "[{\"width\":1920,\"height\":1080,\"refreshRate\":59.94}]".AsSpan(), buffer);
            });
        Assert.HasCount(1, result);
        Assert.AreEqual(1920, result[0].Width);
        Assert.AreEqual(1080, result[0].Height);
        Assert.AreEqual(59.94, result[0].RefreshRate);
    }
}
