using JArvIs.Intelligence.Explanation;

namespace JArvIs.Tests.Intelligence.Explanation;

public class OllamaModelfileTests
{
    private static string[] ReadLines()
    {
        var path = Path.Combine(ExplanationTestData.FindRepoRoot(), "tools", "ollama", "Modelfile");
        Assert.True(File.Exists(path), "tools/ollama/Modelfile est introuvable.");
        return File.ReadAllLines(path);
    }

    [Fact]
    public void Modelfile_HasTheParametersOfTheDossier()
    {
        var lines = ReadLines().Select(l => l.Trim()).ToList();

        Assert.Contains(lines, l => l.StartsWith("FROM ", StringComparison.Ordinal) && l.Length > "FROM ".Length);
        Assert.Contains("PARAMETER temperature 0.2", lines);
        Assert.Contains("PARAMETER num_ctx 4096", lines);
    }

    [Fact]
    public void Modelfile_SystemMessage_IsExactlyThePromptBuilderSystemPrompt()
    {
        const string Quotes = "\"\"\"";
        var text = string.Join("\n", ReadLines());
        var start = text.IndexOf("SYSTEM " + Quotes, StringComparison.Ordinal);
        Assert.True(start >= 0, "Ligne SYSTEM introuvable dans le Modelfile.");

        var from = start + "SYSTEM ".Length + Quotes.Length;
        var end = text.IndexOf(Quotes, from, StringComparison.Ordinal);
        Assert.True(end > from, "Le message SYSTEM n'est pas refermé.");

        Assert.Equal(PromptBuilder.SystemPrompt, text[from..end]);
    }

    [Fact]
    public void ConfigFile_UsesTheModelNameCreatedByTheModelfile()
    {
        var json = File.ReadAllText(Path.Combine(ExplanationTestData.FindRepoRoot(), "config", "llm.json"));

        Assert.Contains("\"model\": \"jarvis-assistant\"", json);
    }

    [Fact]
    public void SetupScript_CreatesJarvisAssistantFromTheModelfile()
    {
        var script = File.ReadAllText(Path.Combine(ExplanationTestData.FindRepoRoot(), "tools", "ollama", "setup.ps1"));

        Assert.Contains("ollama create jarvis-assistant -f", script);
        Assert.Contains("ollama pull", script);
    }
}
