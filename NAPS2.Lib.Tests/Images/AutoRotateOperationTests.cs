using NAPS2.Sdk.Tests;
using Xunit;

namespace NAPS2.Lib.Tests.Images;

public class AutoRotateOperationTests : ContextualTests
{
    [Fact]
    public async Task WithoutTesseract_FinishesInsteadOfWaitingForever()
    {
        // No OCR engine is set up, so Start() can't run. Anything awaiting the operation's result
        // must still get an answer (false) rather than wait forever.
        ScanningContext.OcrEngine = null;
        var op = new AutoRotateOperation(ScanningContext);

        var started = op.Start(new UiImageList(), new List<UiImage>(), new AutoRotateParams());

        Assert.False(started);
        var finished = await Task.WhenAny(op.Success, Task.Delay(2000));
        Assert.Same(op.Success, finished);
        Assert.False(await op.Success);
        Assert.True(op.IsFinished);
    }
}
