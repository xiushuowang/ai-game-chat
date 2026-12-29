using System;
using AIGameChat.Adapters;
using AIGameChat.Core;
using Xunit;

namespace AIGameChat.Core.Tests
{
    public class FallbackContextAdapterTests
    {
        private sealed class FakeAdapter : IContextAdapter
        {
            private readonly Func<GameContext> _fn;
            public FakeAdapter(Func<GameContext> fn) { _fn = fn; }
            public GameContext ReadState() { return _fn(); }
        }

        [Fact]
        public void First_Valid_Wins()
        {
            var first = new FakeAdapter(() => new GameContext { CharacterName = "L2" });
            var second = new FakeAdapter(() => new GameContext { CharacterName = "L0" });
            var fb = new FallbackContextAdapter(first, second);

            GameContext ctx = fb.ReadState();
            Assert.Equal("L2", ctx.CharacterName);
            Assert.Equal("FakeAdapter", fb.LastUsed);
        }

        [Fact]
        public void First_Null_Falls_Back()
        {
            var first = new FakeAdapter(() => null!);
            var second = new FakeAdapter(() => new GameContext { CharacterName = "L0" });
            var fb = new FallbackContextAdapter(first, second);

            GameContext ctx = fb.ReadState();
            Assert.Equal("L0", ctx.CharacterName);
            Assert.NotNull(fb.LastUsed);
        }

        [Fact]
        public void First_Throws_Falls_Back()
        {
            var first = new FakeAdapter(() => throw new InvalidOperationException("boom"));
            var second = new FakeAdapter(() => new GameContext { CharacterName = "L0" });
            var fb = new FallbackContextAdapter(first, second);

            GameContext ctx = fb.ReadState();
            Assert.Equal("L0", ctx.CharacterName);
        }

        [Fact]
        public void All_Fail_Returns_Default_With_Source_None()
        {
            var first = new FakeAdapter(() => null!);
            var second = new FakeAdapter(() => null!);
            var fb = new FallbackContextAdapter(first, second);

            GameContext ctx = fb.ReadState();
            Assert.NotNull(ctx);
            Assert.Null(fb.LastUsed);
            Assert.Equal("none", ctx.Extra["context_source"]);
        }
    }
}
