using JArvIs.Intelligence.Correlation;

namespace JArvIs.Tests.Intelligence.Correlation;

public class ProcessTreeTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 30, 10, 0, 0, TimeSpan.Zero);

    private sealed class ManualClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = T0;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public void IsDescendant_Child_IsDescendantOfParent()
    {
        var tree = new ProcessTree();
        tree.OnProcessStarted(100, 4, T0, "parent.exe");
        tree.OnProcessStarted(200, 100, T0.AddSeconds(5), "child.exe");

        Assert.True(tree.IsDescendant(200, 100));
    }

    [Fact]
    public void IsDescendant_Grandchild_IsDescendantOfGrandparent()
    {
        var tree = new ProcessTree();
        tree.OnProcessStarted(100, 4, T0, "a.exe");
        tree.OnProcessStarted(200, 100, T0.AddSeconds(1), "b.exe");
        tree.OnProcessStarted(300, 200, T0.AddSeconds(2), "c.exe");

        Assert.True(tree.IsDescendant(300, 100));
    }

    [Fact]
    public void IsDescendant_UnrelatedProcess_ReturnsFalse()
    {
        var tree = new ProcessTree();
        tree.OnProcessStarted(100, 4, T0, "a.exe");
        tree.OnProcessStarted(500, 4, T0.AddSeconds(1), "other.exe");

        Assert.False(tree.IsDescendant(500, 100));
    }

    [Fact]
    public void IsDescendant_ParentNewerThanChild_IsNotAnAncestor()
    {
        // Réutilisation de PID : le « parent » 100 a démarré après son enfant 200.
        var tree = new ProcessTree();
        tree.OnProcessStarted(200, 100, T0, "child.exe");
        tree.OnProcessStarted(100, 4, T0.AddMinutes(1), "reused-pid.exe");

        Assert.False(tree.IsDescendant(200, 100));
    }

    [Fact]
    public void IsDescendant_StopsAfter32Levels()
    {
        var tree = new ProcessTree();
        for (var pid = 1; pid <= 40; pid++)
            tree.OnProcessStarted(pid, pid - 1, T0.AddSeconds(pid), $"p{pid}.exe");

        Assert.True(tree.IsDescendant(33, 1));   // 32 niveaux : accepté
        Assert.False(tree.IsDescendant(34, 1));  // 33 niveaux : refusé
    }

    [Fact]
    public void ExitedParent_IsKeptTenMinutes_ThenRemoved()
    {
        var clock = new ManualClock();
        var tree = new ProcessTree(clock);
        tree.OnProcessStarted(100, 4, T0, "parent.exe");
        tree.OnProcessStarted(200, 100, T0.AddSeconds(1), "child.exe");
        tree.OnProcessExited(100);

        clock.Now = T0.AddMinutes(9);
        Assert.True(tree.IsDescendant(200, 100));

        clock.Now = T0.AddMinutes(11);
        Assert.False(tree.IsDescendant(200, 100));
        Assert.Equal(1, tree.Count);
    }

    [Fact]
    public void Count_NeverExceedsCap_AndOldestNodesAreDropped()
    {
        var tree = new ProcessTree();
        for (var pid = 0; pid <= ProcessTree.MaxNodes; pid++)
            tree.OnProcessStarted(pid, 0, T0.AddSeconds(pid), "x.exe");

        Assert.Equal(ProcessTree.MaxNodes, tree.Count);
        Assert.Null(tree.Get(0));
        Assert.NotNull(tree.Get(1));
    }
}
