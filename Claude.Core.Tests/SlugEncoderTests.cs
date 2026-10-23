namespace Claude.Core.Tests;

[TestClass]
public class SlugEncoderTests
{
    [TestMethod]
    public void Encode_WindowsPathWithDriveLetter_ProducesDoubleHyphen()
    {
        Assert.AreEqual("C--Users-example-MegaSchoen",
            SlugEncoder.Encode(@"C:\Users\example\MegaSchoen"));
    }

    [TestMethod]
    public void Encode_PathWithForwardSlashes_HyphenatesEach()
    {
        Assert.AreEqual("-Users-example-Projects-dev-journal",
            SlugEncoder.Encode("/Users/example/Projects/dev-journal"));
    }

    [TestMethod]
    public void Encode_PathWithMixedSeparators_HyphenatesAll()
    {
        Assert.AreEqual("C--Users-example-mix",
            SlugEncoder.Encode(@"C:/Users\example/mix"));
    }

    [TestMethod]
    public void Encode_TrailingSeparator_DoesNotProduceTrailingHyphen()
    {
        // Trailing separator is not part of the canonical cwd we get from Windows; trim before encoding to be safe.
        Assert.AreEqual("C--Users-example", SlugEncoder.Encode(@"C:\Users\example\"));
    }
}
