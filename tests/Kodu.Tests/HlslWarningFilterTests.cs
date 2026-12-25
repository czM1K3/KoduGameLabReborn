using System.Collections.Generic;
using Boku.ContentPipeline.Effects;
using Microsoft.Xna.Framework.Content.Pipeline;
using Xunit;

namespace Kodu.Tests
{
    public class HlslWarningFilterTests
    {
        class RecordingLogger : ContentBuildLogger
        {
            public List<string> Messages = new List<string>();
            public override void Log(LogLevel level, string message) { Messages.Add(message); }
        }

        [Fact]
        public void DropsOnlyTheIntendedWarnings()
        {
            var inner = new RecordingLogger();
            var filter = new HlslWarningFilterLogger(inner);

            filter.Log(LogLevel.Warning, "a.fx(1,1): warning X3206: implicit truncation");
            filter.Log(LogLevel.Warning, "a.fx(2,1): warning X3206: implicit truncation");
            filter.Log(LogLevel.Warning, "a.fx(3,1): warning X3576: semantics overridden");
            filter.Log(LogLevel.Warning, "a.fx(4,1): warning X4000: uninitialized");
            filter.Log(LogLevel.Error, "a.fx(5,1): warning X3206: at error level");

            Assert.Equal(2, filter.Dropped["X3206"]);
            Assert.Equal(1, filter.Dropped["X3576"]);
            Assert.Equal(2, inner.Messages.Count);
        }
    }
}
