using AutomationFramework.Core.Results;
using Xunit;

namespace AutomationFramework.Tests.Tests;

public class ResultTests
{
    [Fact]
    public void Ok_ShouldSetSuccess()
    {
        var result = Result.Ok("完成");

        Assert.True(result.IsSuccess);
        Assert.Equal("完成", result.Message);
        Assert.Equal(string.Empty, result.ErrorCode);
    }

    [Fact]
    public void Fail_ShouldSetErrorCode()
    {
        var result = Result<int>.Fail("失败", "TEST_ERROR");

        Assert.False(result.IsSuccess);
        Assert.Equal("TEST_ERROR", result.ErrorCode);
        Assert.Equal(default, result.Value);
    }

    [Fact]
    public void GenericOk_ShouldCarryValue()
    {
        var result = Result<string>.Ok("value");

        Assert.True(result.IsSuccess);
        Assert.Equal("value", result.Value);
    }
}
