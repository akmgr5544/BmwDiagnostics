using Diag.Knowledge.Exceptions;

namespace Diag.Knowledge.Tests.Exceptions;

public class KnowledgePackExceptionTests
{
    [Fact]
    public void KnowledgePackException_MessageJoinsProblemsWithNewlines()
    {
        var ex = new KnowledgePackException(["a.yaml: one", "b.yaml: two"]);

        Assert.Equal($"a.yaml: one{Environment.NewLine}b.yaml: two", ex.Message);
        Assert.Equal(2, ex.Problems.Count);
    }
}
