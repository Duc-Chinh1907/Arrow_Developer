using Arrow.Business.UseCases;
using Arrow.Common;
using Arrow.Common.Verification;
using Arrow.DataAccess.JavaHelper;

namespace Arrow.Business.Tests.UseCases;

/// <summary>Warnings on a VALID suite before the write question (P04 §7.1, team test of 55 projects, 11/12/2026).</summary>
public class SuiteChecksTests
{
    private static CalledMethodsResult Called(bool parsed, params string[] names) => new(parsed, names, [], [], []);

    // N05: the suite only builds the object and never calls open().
    [Fact]
    public void ASuiteThatCallsNoMethodOfAClassIsFlagged()
    {
        Assert.Equal(
            "RedirectGuard: bộ test VALID nhưng không gọi method nào của RedirectGuard (chỉ tạo đối tượng), nên không kiểm tra hành vi của class; xem lại trước khi ghi vào project.",
            SuiteChecks.NoCutMethodCalled("RedirectGuard", CutKind.Class, Called(true)));
        Assert.Null(SuiteChecks.NoCutMethodCalled("RedirectGuard", CutKind.Class, Called(true, "open")));
        Assert.Null(SuiteChecks.NoCutMethodCalled("RedirectGuard", CutKind.Class, Called(false)));
        Assert.Null(SuiteChecks.NoCutMethodCalled("Money", CutKind.Record, Called(true)));
        Assert.Null(SuiteChecks.NoCutMethodCalled("Status", CutKind.Enum, Called(true)));
    }

    // K01: c0 expected 20, the code returns 10, and the repair changed the expectation.
    [Fact]
    public void ChangedExpectationsAreListed()
    {
        Assert.Null(SuiteChecks.ChangedExpectations("LoyaltyTiers", []));

        var one = SuiteChecks.ChangedExpectations("LoyaltyTiers", [new FailureInfo("discountAt120", "org.opentest4j.AssertionFailedError", "expected: <20> but was: <10>")]);
        Assert.Equal(
            "LoyaltyTiers: 1 test từng fail vì kết quả của code khác kỳ vọng, rồi được vòng sửa đổi kỳ vọng cho khớp code (discountAt120: expected: <20> but was: <10>). "
            + "Nếu kỳ vọng ban đầu mới đúng ý đồ thì code có thể có bug; xem lại trước khi ghi vào project.",
            one);

        var many = Enumerable.Range(1, 5).Select(i => new FailureInfo($"t{i}", "AssertionError", i == 1 ? new string('x', 200) : $"expected {i}")).ToList();
        var text = SuiteChecks.ChangedExpectations("A", many)!;
        Assert.Contains("A: 5 test", text, StringComparison.Ordinal);
        Assert.Contains("t1: " + new string('x', SuiteChecks.MaxMessage - 1) + "…; t2: expected 2; t3: expected 3; và 2 test khác)", text, StringComparison.Ordinal);
    }
}
