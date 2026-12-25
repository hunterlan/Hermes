using System.Diagnostics;
using Hermes.Core.Models;
using Hermes.Core.Variables;

namespace Hermes.Core.Tests;

public class VariableResolverTests
{
    [Theory]
    [InlineData("{{token}}", true)]
    [InlineData(" {{ token }} ", true)]
    [InlineData("{{prefix}}{{token}}", true)]
    [InlineData("Bearer {{token}}", false)]
    [InlineData("abc123", false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData(null, false)]
    public void Tells_text_made_only_of_variables(string? text, bool expected) =>
        Assert.Equal(expected, VariableResolver.IsOnlyVariables(text));

    [Fact]
    public void Resolves_with_environment_overriding_collection_and_globals()
    {
        var scope = new VariableScopeBuilder()
            .AddLayer([new Variable("host", "global"), new Variable("g", "1")])
            .AddLayer([new Variable("host", "collection")])
            .AddLayer([new Variable("host", "env")])
            .Build();

        Assert.Equal("env/1", VariableResolver.Resolve("{{host}}/{{g}}", scope));
    }

    [Fact]
    public void Leaves_unknown_variables_untouched()
    {
        Assert.Equal("a {{missing}} b", VariableResolver.Resolve("a {{missing}} b", VariableScope.Empty));
    }

    [Fact]
    public void Resolves_nested_variables()
    {
        var scope = new VariableScopeBuilder().Set("base", "{{scheme}}://x").Set("scheme", "https").Build();
        Assert.Equal("https://x/a", VariableResolver.Resolve("{{base}}/a", scope));
    }

    [Fact]
    public void Self_reference_does_not_loop_forever()
    {
        var scope = new VariableScopeBuilder().Set("a", "{{a}}").Build();
        Assert.Equal("{{a}}", VariableResolver.Resolve("{{a}}", scope));
    }

    [Fact]
    public void Disabled_variables_and_current_values()
    {
        var scope = new VariableScopeBuilder().AddLayer(
        [
            new Variable("a", "initial") { CurrentValue = "current" },
            new Variable("b", "x") { Enabled = false },
        ]).Build();
        Assert.Equal("current {{b}}", VariableResolver.Resolve("{{a}} {{b}}", scope));
    }

    [Fact]
    public void Dynamic_variables_resolve()
    {
        var guid = VariableResolver.Resolve("{{$guid}}", VariableScope.Empty);
        Assert.True(Guid.TryParse(guid, out _));
        Assert.Matches(@"^\d+$", VariableResolver.Resolve("{{$timestamp}}", VariableScope.Empty));
    }

    [Fact]
    public void FindVariables_reports_positions()
    {
        var matches = VariableResolver.FindVariables("x{{a}}y{{ b }}").ToList();
        Assert.Equal(2, matches.Count);
        Assert.Equal((1, 5, "a"), (matches[0].Start, matches[0].Length, matches[0].Name));
        Assert.Equal("b", matches[1].Name);
    }

    [Fact]
    public void A_replay_hands_out_only_the_values_recorded_before_it()
    {
        var log = new DynamicValueLog();
        var recording = VariableScope.Empty.WithDynamicValues(log);
        var first = VariableResolver.Resolve("{{$guid}}", recording);

        var replay = VariableScope.Empty.WithDynamicValues(log.Replay());
        var recordedLater = VariableResolver.Resolve("{{$guid}}", recording);

        Assert.Equal(first, VariableResolver.Resolve("{{$guid}}", replay));
        Assert.NotEqual(recordedLater, VariableResolver.Resolve("{{$guid}}", replay));
    }

    [Fact]
    public void Masking_or_adding_dynamic_values_leaves_the_original_scope_untouched()
    {
        var scope = new VariableScopeBuilder()
            .AddLayer([new Variable("apiKey", "s3cret") { Type = VariableType.Secret }, new Variable("host", "h")])
            .Build();

        var masked = scope.WithSecretsMasked();
        var withLog = scope.WithDynamicValues(new DynamicValueLog());

        const string text = "{{host}}:{{apiKey}}";
        Assert.Equal($"h:{VariableScope.MaskedValue}", VariableResolver.Resolve(text, masked));
        Assert.Equal("h:s3cret", VariableResolver.Resolve(text, scope));
        Assert.Equal("h:s3cret", VariableResolver.Resolve(text, withLog));
    }

    [Fact]
    public void A_built_scope_does_not_change_when_the_builder_does()
    {
        var builder = new VariableScopeBuilder().Set("a", "1");
        var scope = builder.Build();

        builder.Set("a", "2").Set("b", "3");

        Assert.Equal("1", scope.Values["a"]);
        Assert.False(scope.TryGet("b", out _));
        Assert.Empty(VariableScope.Empty.Values);
    }

    [Fact]
    public void Resolves_several_levels_and_references_assembled_from_values()
    {
        var scope = new VariableScopeBuilder()
            .Set("url", "{{base}}/{{path}}").Set("base", "{{scheme}}://{{host}}").Set("scheme", "https")
            .Set("host", "{{{{stage}}_host}}").Set("stage", "dev").Set("dev_host", "dev.test").Set("path", "{{id}}/{{id}}")
            .Set("id", "7")
            .Build();

        Assert.Equal("https://dev.test/7/7", VariableResolver.Resolve("{{url}}", scope));
    }

    [Theory]
    [InlineData("{{a}}")]
    [InlineData("x-{{a}}-y-{{b}}")]
    [InlineData("{{self}}")]
    [InlineData("{{one}} {{two}} {{three}}")]
    [InlineData("{{twice}}")]
    public void A_cyclic_reference_is_left_as_written(string text)
    {
        var scope = new VariableScopeBuilder()
            .Set("a", "{{b}}").Set("b", "{{a}}").Set("self", "<{{self}}>")
            .Set("one", "{{two}}").Set("two", "{{three}}").Set("three", "{{one}}")
            .Set("twice", "{{twice}}{{twice}}")
            .Build();

        Assert.Equal(text, VariableResolver.Resolve(text, scope));
    }

    [Fact]
    public void Only_the_cyclic_part_of_a_value_is_left()
    {
        var scope = new VariableScopeBuilder()
            .Set("start", "{{ok}}/{{a}}").Set("ok", "1").Set("a", "{{b}}").Set("b", "{{a}}")
            .Build();

        Assert.Equal("1/{{a}}", VariableResolver.Resolve("{{start}}", scope));
        Assert.True(VariableResolver.CanResolve("start", scope));
        Assert.False(VariableResolver.CanResolve("a", scope));
    }

    [Fact]
    public void A_masked_scope_leaves_the_same_cycles()
    {
        var scope = new VariableScopeBuilder()
            .AddLayer([new Variable("secret", "{{plain}}") { Type = VariableType.Secret }, new Variable("plain", "{{secret}}")])
            .Build();

        Assert.Equal("{{plain}}", VariableResolver.Resolve("{{plain}}", scope.WithSecretsMasked()));
    }

    [Fact]
    public void A_long_chain_does_not_overflow_the_stack()
    {
        const int Length = 50_000;
        var builder = new VariableScopeBuilder();
        for (var i = 0; i < Length; i++)
        {
            builder.Set($"v{i}", $"{{{{v{(i + 1) % Length}}}}}");
        }

        Assert.Equal("{{v0}}", VariableResolver.Resolve("{{v0}}", builder.Build()));
    }

    [Theory]
    [InlineData("x")]
    [InlineData("")]
    public void An_explosive_set_of_variables_stays_within_the_limit_and_returns_quickly(string leaf)
    {
        const int References = 1000;
        const int Levels = 8;
        var builder = new VariableScopeBuilder().Set($"v{Levels}", leaf);
        for (var level = 0; level < Levels; level++)
        {
            builder.Set($"v{level}", string.Concat(Enumerable.Repeat($"{{{{v{level + 1}}}}}", References)));
        }

        var scope = builder.Build();
        const string Text = "{{v0}}";

        var watch = Stopwatch.StartNew();
        var result = VariableResolver.Resolve(Text, scope);

        Assert.InRange(result.Length, 0, Text.Length + VariableResolver.MaxExpandedLength);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30), $"Took {watch.Elapsed}");
    }

    [Fact]
    public void One_pass_cannot_multiply_a_large_text_past_the_limit()
    {
        var scope = new VariableScopeBuilder().Set("big", new string('x', VariableResolver.MaxExpandedLength / 4)).Build();
        var text = string.Concat(Enumerable.Repeat("{{big}}", 100_000));

        var result = VariableResolver.Resolve(text, scope);

        Assert.InRange(result.Length, text.Length, text.Length + VariableResolver.MaxExpandedLength);
        Assert.Contains("{{big}}", result);
    }

    [Fact]
    public void A_large_literal_text_is_resolved_and_not_cut()
    {
        var filler = new string('x', 5 * VariableResolver.MaxExpandedLength);
        var scope = new VariableScopeBuilder().Set("a", "value").Build();

        Assert.Equal(filler + "value" + filler, VariableResolver.Resolve(filler + "{{a}}" + filler, scope));
    }
}

