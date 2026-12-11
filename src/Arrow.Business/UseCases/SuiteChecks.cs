using Arrow.Common;
using Arrow.Common.Verification;
using Arrow.DataAccess.JavaHelper;

namespace Arrow.Business.UseCases;

/// <summary>
/// Checks of a VALID suite before the write question (P04 §7.1, team test of 55 projects, 11/12/2026). They only warn: the suite stays
/// VALID and is still offered for writing, and nothing they find changes a state, a count or a measure.
/// </summary>
public static class SuiteChecks
{
    /// <summary>Tag and event kind of a suite that calls no method of the CUT.</summary>
    public const string NoCutMethodCalledKind = "no_cut_method_called";

    /// <summary>Tag and event kind of a suite whose failing expectations the repair changed.</summary>
    public const string ChangedExpectationsKind = "changed_expectations";

    /// <summary>Failures named in the warning; the others are counted.</summary>
    public const int ShownFailures = 3;

    /// <summary>Longest failure message shown, in characters.</summary>
    public const int MaxMessage = 120;

    /// <summary>
    /// The suite calls no method declared in the CUT, at most its constructor (team test N05: a VALID suite that never called
    /// <c>open()</c>). Only for classes: a record or an enum has methods it does not declare (accessors, <c>values()</c>). Null when
    /// java-helper could not parse the code or a method is called.
    /// </summary>
    public static string? NoCutMethodCalled(string simpleName, CutKind kind, CalledMethodsResult called) =>
        kind == CutKind.Class && called.Parsed && called.Called.Count == 0
            ? $"{simpleName}: bộ test VALID nhưng không gọi method nào của {simpleName} (chỉ tạo đối tượng), nên không kiểm tra hành vi của class; xem lại trước khi ghi vào project."
            : null;

    /// <summary>
    /// Expectations that failed against the code (state ASSERTION) and that the repair changed until the suite passed (team test
    /// K01, K03): the first expectation may have been the intended one, and the code may have a bug. Null when there are none.
    /// </summary>
    public static string? ChangedExpectations(string simpleName, IReadOnlyList<FailureInfo> failures)
    {
        if (failures.Count == 0)
        {
            return null;
        }

        static string Short(string text)
        {
            var line = text.ReplaceLineEndings(" ").Trim();
            return line.Length <= MaxMessage ? line : line[..(MaxMessage - 1)] + "…";
        }

        var shown = string.Join("; ", failures.Take(ShownFailures).Select(f => $"{f.Method}: {Short(f.Message!)}"));
        var more = failures.Count > ShownFailures ? $"; và {failures.Count - ShownFailures} test khác" : "";
        return $"{simpleName}: {failures.Count} test từng fail vì kết quả của code khác kỳ vọng, rồi được vòng sửa đổi kỳ vọng cho khớp code ({shown}{more}). "
               + "Nếu kỳ vọng ban đầu mới đúng ý đồ thì code có thể có bug; xem lại trước khi ghi vào project.";
    }
}
