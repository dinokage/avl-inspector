using System.Text.Json;
using AvlInspector.Cli;

namespace AvlInspector.Tests;

public class CliTests
{
    private static async Task<(int Exit, string Out, string Err)> Run(string stdin, params string[] args)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var exit = await Cli.Cli.RunAsync(args, new StringReader(stdin), stdout, stderr);
        return (exit, stdout.ToString(), stderr.ToString());
    }

    [Fact]
    public async Task Decode_prints_an_annotated_tree()
    {
        var (exit, output, _) = await Run("", "decode", Vectors.Codec8Single);

        Assert.Equal(0, exit);
        Assert.Contains("0x08 (Codec 8)", output);
        Assert.Contains("CRC-16", output);
        Assert.Contains("(Valid)", output);
    }

    [Fact]
    public async Task Decode_reads_stdin_and_emits_json()
    {
        var (exit, output, _) = await Run(Vectors.Codec16, "decode", "--json", "-");

        Assert.Equal(0, exit);
        using var json = JsonDocument.Parse(output);
        Assert.Equal(16, json.RootElement.GetProperty("codecId").GetInt32());
        Assert.Equal(2, json.RootElement.GetProperty("records").GetArrayLength());
    }

    [Fact]
    public async Task Decode_fails_on_invalid_hex()
    {
        var (exit, _, err) = await Run("", "decode", "XYZ");

        Assert.Equal(1, exit);
        Assert.Contains("invalid hex", err);
    }

    [Fact]
    public async Task Unknown_command_is_a_usage_error()
    {
        var (exit, _, err) = await Run("", "frobnicate");

        Assert.Equal(2, exit);
        Assert.Contains("Unknown command", err);
    }
}
