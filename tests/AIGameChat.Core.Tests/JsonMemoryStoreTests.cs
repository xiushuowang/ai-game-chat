using System;
using System.Collections.Generic;
using System.IO;
using AIGameChat.Core;
using Xunit;

public class JsonMemoryStoreTests
{
    [Fact]
    public void AppendAndGetRecent_OrderAndCount()
    {
        var store = new JsonMemoryStore();
        store.AppendRound("c1", "u1", "a1", "normal");
        store.AppendRound("c1", "u2", "a2", "shy");
        var recent = store.GetRecent("c1", 16);
        Assert.Equal(4, recent.Count);
        Assert.Equal("a2", recent[3].Content);
    }

    [Fact]
    public void SaveAndLoad_Roundtrip()
    {
        var store = new JsonMemoryStore();
        store.AppendRound("c1", "u1", "a1", "normal");
        store.AddFacts("c1", new List<string> { "事实1" });
        string path = Path.Combine(Path.GetTempPath(), "mem_test_" + Guid.NewGuid().ToString("N") + ".json");
        store.Save(path);

        var store2 = new JsonMemoryStore();
        store2.Load(path);
        Assert.Equal("事实1", store2.GetFacts("c1")[0]);
        Assert.Equal(2, store2.GetRecent("c1", 16).Count);
        File.Delete(path);
    }

    [Fact]
    public void NeedsConsolidate_TriggersAfterThreshold()
    {
        var store = new JsonMemoryStore();
        for (int i = 0; i < 9; i++) store.AppendRound("c1", "u" + i, "a" + i, "normal");
        Assert.True(store.NeedsConsolidate("c1"));
    }

    [Fact]
    public void AddFacts_Deduplicates()
    {
        var store = new JsonMemoryStore();
        store.AddFacts("c1", new List<string> { "A", "A", "B" });
        Assert.Equal(2, store.GetFacts("c1").Count);
    }
}
