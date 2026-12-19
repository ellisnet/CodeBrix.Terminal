using SilverAssertions;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Xunit;

namespace CodeBrix.Terminal.Engine.Tests.EscapeSequence;

/// <summary>
/// Tests for OSC strings (ESC ] Ps ; Pt BEL): every byte of the string reaches the
/// handler, also when the string arrives split over several Feed calls or ends exactly
/// at the end of the bytes fed, and an OSC the engine does not handle is reported
/// through Terminal.DiagnosticReported.
/// </summary>
public class OscTests
{
    static Terminal CreateTerminal ()
        => new Terminal (null, new TerminalOptions { Cols = 40, Rows = 5 });

    static byte [] Bytes (string text) => Encoding.UTF8.GetBytes (text);

    [Fact]
    public void Osc_2_sets_the_title ()
    {
        //Arrange
        var terminal = CreateTerminal ();

        //Act
        terminal.Feed ("\u001b]2;hello world\u0007");

        //Assert
        terminal.Title.Should ().Be ("hello world");
    }

    [Fact]
    public void Osc_1_sets_only_the_icon_title ()
    {
        //Arrange
        var terminal = CreateTerminal ();
        terminal.Feed ("\u001b]2;window\u0007");

        //Act
        terminal.Feed ("\u001b]1;icon\u0007");

        //Assert
        terminal.IconTitle.Should ().Be ("icon");
        terminal.Title.Should ().Be ("window");
    }

    [Fact]
    public void Osc_split_over_two_feeds_keeps_every_byte ()
    {
        //Arrange
        var terminal = CreateTerminal ();

        //Act
        terminal.Feed (Bytes ("\u001b]2;fir"));
        terminal.Feed (Bytes ("st part\u0007"));

        //Assert
        terminal.Title.Should ().Be ("first part");
    }

    [Fact]
    public void Osc_fed_one_byte_at_a_time_keeps_every_byte ()
    {
        //Arrange
        var terminal = CreateTerminal ();

        //Act
        foreach (var b in Bytes ("\u001b]2;bytewise\u0007"))
            terminal.Feed (new [] { b });

        //Assert
        terminal.Title.Should ().Be ("bytewise");
    }

    [Fact]
    public void Osc_ending_at_the_fed_length_does_not_read_past_it ()
    {
        //Arrange
        var terminal = CreateTerminal ();
        var data = Bytes ("\u001b]2;ab" + "XYZ");

        //Act
        terminal.Feed (data, data.Length - 3);
        terminal.Feed (Bytes ("\u0007"));

        //Assert
        terminal.Title.Should ().Be ("ab");
    }

    [Fact]
    public void Unhandled_osc_is_reported_with_its_whole_identifier ()
    {
        //Arrange
        var terminal = CreateTerminal ();
        var messages = new List<string> ();
        terminal.DiagnosticReported += (source, message) => messages.Add (message);

        //Act
        terminal.Feed ("\u001b]777;notify\u0007");

        //Assert
        messages.Should ().HaveCount (1);
        messages [0].Should ().Be ("ERROR: Unknown OSC code\n    0: 777\n    1: notify");
    }

    [Fact]
    public void Osc_of_digits_only_is_that_identifier_with_empty_data ()
    {
        //Arrange
        var terminal = CreateTerminal ();
        var messages = new List<string> ();
        terminal.DiagnosticReported += (source, message) => messages.Add (message);

        //Act
        terminal.Feed ("\u001b]104\u0007");

        //Assert
        messages.Should ().HaveCount (1);
        messages [0].Should ().Be ("ERROR: Unknown OSC code\n    0: 104\n    1: ");
    }

    [Fact]
    public void Osc_without_a_semicolon_that_is_not_all_digits_is_malformed ()
    {
        //Arrange
        var terminal = CreateTerminal ();
        var messages = new List<string> ();
        terminal.DiagnosticReported += (source, message) => messages.Add (message);

        //Act
        terminal.Feed ("\u001b]10x4\u0007");

        //Assert
        messages.Should ().HaveCount (1);
        messages [0].Should ().Be ("ERROR: Unknown OSC code\n    0: -1\n    1: 10x4");
    }

    [Fact]
    public void Osc_of_digits_too_large_for_an_int_is_malformed ()
    {
        //Arrange
        var terminal = CreateTerminal ();
        var messages = new List<string> ();
        terminal.DiagnosticReported += (source, message) => messages.Add (message);

        //Act
        terminal.Feed ("\u001b]99999999999\u0007");

        //Assert
        messages.Should ().HaveCount (1);
        messages [0].Should ().Be ("ERROR: Unknown OSC code\n    0: -1\n    1: 99999999999");
    }

    [Fact]
    public unsafe void Parser_hands_a_bare_osc_identifier_to_its_handler ()
    {
        //Arrange
        using var parser = new EscapeSequenceParser ();
        var received = new List<string> ();
        parser.SetOscHandler (104, data => received.Add (data));
        parser.SetOscHandlerFallback ((identifier, data) => received.Add ($"fallback {identifier} {data}"));
        var bytes = Bytes ("\u001b]104\u0007\u001b]104;3\u0007");

        //Act
        fixed (byte* p = bytes)
            parser.Parse (p, bytes.Length);

        //Assert
        received.Should ().Equal ("", "3");
    }

    [Fact]
    public void DiagnosticReported_receives_the_source_terminal ()
    {
        //Arrange
        var terminal = CreateTerminal ();
        Terminal reported = null;
        terminal.DiagnosticReported += (source, message) => reported = source;

        //Act
        terminal.Feed ("\u001b]777;notify\u0007");

        //Assert
        reported.Should ().BeSameAs (terminal);
    }
}

/// <summary>
/// The engine writes nothing to standard output for sequences it does not handle.
/// These tests swap Console.Out, so they run alone.
/// </summary>
[Collection (nameof (StandardOutputCollection))]
public class OscStandardOutputTests
{
    [Fact]
    public void Unhandled_sequences_write_nothing_to_standard_output ()
    {
        //Arrange
        var terminal = new Terminal (null, new TerminalOptions { Cols = 40, Rows = 5 });
        var captured = new StringWriter ();
        var original = Console.Out;
        Console.SetOut (captured);

        //Act
        try {
            terminal.Feed ("\u001b]104\u0007");
            terminal.Feed ("\u001b]777;notify\u0007");
        } finally {
            Console.SetOut (original);
        }

        //Assert
        captured.ToString ().Should ().BeEmpty ();
    }
}

/// <summary>
/// Runs the tests that swap Console.Out without any other test in parallel.
/// </summary>
[CollectionDefinition (nameof (StandardOutputCollection), DisableParallelization = true)]
public class StandardOutputCollection
{
}
