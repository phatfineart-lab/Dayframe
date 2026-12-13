using Dayframe;
using System;
using System.Linq;

/// <summary>Covers the music player's track ordering without touching an audio device.</summary>
internal static class MusicChecks
{
    public static void Logic()
    {
        var queue = new MusicQueue();
        queue.SetTracks(["a", "b", "c"]);
        queue.Select("a");

        if (queue.Next(true) != "b" || queue.Previous() != "a") throw new Exception("Music: plain next or previous failed.");
        queue.Select("c");
        if (queue.Next(true) != null) throw new Exception("Music: repeat off did not stop at the end of the list.");
        if (queue.Next(false) != "a") throw new Exception("Music: pressing next at the end did not wrap round.");
        if (queue.Previous() != "b") throw new Exception("Music: previous from the last track failed.");

        queue.Repeat = RepeatMode.All;
        if (queue.Next(true) != "a") throw new Exception("Music: repeat all did not wrap round.");
        queue.Select("a");
        if (queue.Previous() != "c") throw new Exception("Music: repeat all did not wrap backwards.");

        queue.Repeat = RepeatMode.One;
        queue.Select("b");
        if (queue.Next(true) != "b") throw new Exception("Music: repeat one did not replay the track.");
        if (queue.Next(false) != "c") throw new Exception("Music: pressing next under repeat one did not move on.");

        queue.Repeat = RepeatMode.Off;
        queue.Select("b");
        queue.SetShuffle(true);
        if (queue.Order.Count != 3 || queue.Order.Distinct().Count() != 3 || queue.Order[0] != "b")
            throw new Exception("Music: shuffling lost a track or moved the one playing.");
        queue.SetShuffle(false);
        if (!queue.Order.SequenceEqual(["a", "b", "c"])) throw new Exception("Music: turning shuffle off did not restore the list order.");

        // A shuffled lap reshuffles when it wraps, and the track that just finished must not be the
        // one that starts the next lap — otherwise it plays twice in a row, every lap.
        var shuffled = new MusicQueue { Repeat = RepeatMode.All };
        shuffled.SetTracks(["a", "b", "c", "d", "e"]);
        shuffled.SetShuffle(true);
        for (var attempt = 0; attempt < 40; attempt++)
        {
            var last = shuffled.Order[^1];
            shuffled.Select(last);
            if (shuffled.Next(true) == last) throw new Exception("Music: a shuffled lap replayed the track that just finished.");
            shuffled.Select(shuffled.Order[^1]);
            if (shuffled.Next(false) == shuffled.CurrentId) throw new Exception("Music: pressing next at the end of a shuffled lap replayed the same track.");
        }

        // Removing the playing track must not leave the queue pointing at something that is gone.
        queue.Select("b");
        queue.SetTracks(["a", "c"]);
        if (queue.CurrentId != null || queue.Next(false) != "a") throw new Exception("Music: a removed track stayed current.");

        var empty = new MusicQueue();
        if (empty.Next(false) != null || empty.Next(true) != null || empty.Previous() != null)
            throw new Exception("Music: an empty playlist did not answer with nothing.");

        if (!MusicQueue.IsAudio(@"C:\songs\Track.MP3") || MusicQueue.IsAudio(@"C:\photos\holiday.png"))
            throw new Exception("Music: audio files were not recognised by extension.");
        if (MusicTrack.FromFile(@"C:\songs\Night Drive.mp3").DisplayName != "Night Drive")
            throw new Exception("Music: a track did not take its name from the file.");

        Console.WriteLine("Music queue: next, previous, repeat off/all/one, shuffle and removal passed.");
    }
}
