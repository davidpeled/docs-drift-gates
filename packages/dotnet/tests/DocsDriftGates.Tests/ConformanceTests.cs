namespace DocsDriftGates.Tests;

using System;
using System.Linq;
using Xunit;

public sealed class ConformanceTests
{
    public static TheoryData<string> Cases()
    {
        var data = new TheoryData<string>();
        foreach (var c in Conformance.Load("csharp"))
        {
            data.Add(c.Name);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Case_reports_the_expected_findings(string name)
    {
        var testCase = Conformance.Load("csharp").Single(c => c.Name == name);
        var result = Conformance.With(testCase, (root, baseRef) => Runner.Run(root, baseRef, testCase.Gates));
        var found = result.Findings.Select(f => $"{f.File}:{f.Line} {f.Code}").Order(StringComparer.Ordinal).ToList();
        var details = string.Join("\n", result.Findings.Select(f => $"{f.File}:{f.Line} {f.Code} {f.Message}"));
        Assert.True(testCase.Expected.SequenceEqual(found), $"{testCase.Description}\nexpected:\n{string.Join("\n", testCase.Expected)}\nfound:\n{details}");
    }

    [Fact]
    public void Every_shared_case_runs()
    {
        Assert.Contains(Conformance.Load("csharp"), c => c.Name == "commands/basic");
        Assert.Contains(Conformance.Load("csharp"), c => c.Name == "drift/csharp");
        Assert.DoesNotContain(Conformance.Load("csharp"), c => c.Name == "drift/python");
    }
}
