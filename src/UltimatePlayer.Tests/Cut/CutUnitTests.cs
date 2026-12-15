using UltimatePlayer.Core.Cut;

namespace UltimatePlayer.Tests.Cut;

public class CutUnitTests
{
    private static readonly string Dir = Path.Combine(Path.GetTempPath(), "vidéos");

    [Fact]
    public void Le_nom_du_clip_decoupe_prend_le_suffixe_cut()
    {
        var output = CutNaming.GetAvailableOutputPath(Path.Combine(Dir, "Counter-Strike_001.mp4"), _ => false);
        Assert.Equal(Path.Combine(Dir, "Counter-Strike_001_cut.mp4"), output);
    }

    [Fact]
    public void Les_noms_existants_ne_sont_jamais_reutilises()
    {
        var existing = new HashSet<string>
        {
            Path.Combine(Dir, "clip_cut.mp4"),
            Path.Combine(Dir, "clip_cut_2.mp4"),
        };
        var output = CutNaming.GetAvailableOutputPath(Path.Combine(Dir, "clip.mp4"), existing.Contains);
        Assert.Equal(Path.Combine(Dir, "clip_cut_3.mp4"), output);
    }

    [Fact]
    public void Le_fichier_temporaire_est_dans_le_meme_dossier_et_ignore_par_la_liste()
    {
        var temp = CutNaming.GetTemporaryPath(Path.Combine(Dir, "clip_cut.mp4"), _ => false);
        Assert.Equal(Path.Combine(Dir, "clip_cut.tmp.mp4"), temp);
        Assert.True(UltimatePlayer.Core.Media.MediaFormats.IsTemporaryOrPartial(temp));

        var second = CutNaming.GetTemporaryPath(Path.Combine(Dir, "clip_cut.mp4"), p => p == temp);
        Assert.Equal(Path.Combine(Dir, "clip_cut.2.tmp.mp4"), second);
        Assert.True(UltimatePlayer.Core.Media.MediaFormats.IsTemporaryOrPartial(second));
    }

    [Fact]
    public void Le_mode_precis_est_refuse_pour_webm()
    {
        Assert.False(CutCommandBuilder.SupportsPreciseMode("a.webm"));
        Assert.True(CutCommandBuilder.SupportsPreciseMode("a.mp4"));
        Assert.True(CutCommandBuilder.SupportsPreciseMode("a.mkv"));
    }

    [Fact]
    public void Les_commandes_n_ecrasent_jamais_et_gardent_toutes_les_pistes_audio()
    {
        var fast = CutCommandBuilder.BuildFast("in.mp4", "out.tmp.mp4", TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(9));
        var precise = CutCommandBuilder.BuildPrecise("in.mp4", "out.tmp.mp4", TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(9), CutCommandBuilder.CpuEncoder);

        foreach (var args in new[] { fast, precise })
        {
            Assert.Contains("-n", args);
            Assert.DoesNotContain("-y", args);
            Assert.Contains("0:a?", args);
            Assert.Equal("out.tmp.mp4", args[^1]);
        }

        Assert.Equal("copy", fast[fast.IndexOf("-c") + 1]);
        Assert.Equal("4.001000", fast[fast.IndexOf("-ss") + 1]);
        Assert.Equal("libx264", precise[precise.IndexOf("-c:v") + 1]);
        Assert.Equal("18", precise[precise.IndexOf("-crf") + 1]);
        Assert.Equal("medium", precise[precise.IndexOf("-preset") + 1]);
        Assert.Equal("copy", precise[precise.IndexOf("-c:a") + 1]);
        Assert.Equal("4.000000", precise[precise.IndexOf("-t") + 1]);
    }

    [Fact]
    public void La_commande_nvenc_utilise_la_qualite_constante()
    {
        var args = CutCommandBuilder.BuildPrecise("in.mkv", "out.tmp.mkv", TimeSpan.Zero, TimeSpan.FromSeconds(3), CutCommandBuilder.NvencEncoder);
        Assert.Equal("h264_nvenc", args[args.IndexOf("-c:v") + 1]);
        Assert.Equal("19", args[args.IndexOf("-cq") + 1]);
        Assert.DoesNotContain("-movflags", args);
    }

    [Fact]
    public void L_avancement_et_le_temps_restant_viennent_de_la_vitesse_mesuree()
    {
        var parser = new FfmpegProgressParser(TimeSpan.FromSeconds(60));
        Assert.Null(parser.Feed("frame=10"));
        Assert.Null(parser.Feed("out_time_us=15000000"));
        Assert.Null(parser.Feed("speed=1.5x"));
        var progress = parser.Feed("progress=continue");

        Assert.NotNull(progress);
        Assert.Equal(0.25, progress!.Value.Fraction!.Value, 3);
        Assert.Equal(30, progress.Value.Remaining!.Value.TotalSeconds, 3); // 45 s restantes à 1,5x
        Assert.Equal(1.5, progress.Value.EncodingSpeed);

        Assert.Null(parser.Feed("speed=N/A"));
        Assert.Null(parser.Feed("progress=continue")!.Value.Remaining);

        Assert.Equal(1.0, parser.Feed("progress=end")!.Value.Fraction);
    }

    [Fact]
    public void Le_choix_de_l_image_cle_prend_la_plus_proche_avant_le_debut()
    {
        var csv = "0.000000,0.000000,K__\n0.033333,0.033333,___\n2.000000,1.933333,K__\n4.000000,3.933333,K__,\n5.100000,5.100000,___\nN/A,6.000000,K_D\n";
        Assert.Equal(TimeSpan.FromSeconds(4), FfprobeClient.PickKeyframe(csv, TimeSpan.FromSeconds(5.2)));
        Assert.Equal(TimeSpan.FromSeconds(4), FfprobeClient.PickKeyframe(csv, TimeSpan.FromSeconds(4)));
        Assert.Equal(TimeSpan.FromSeconds(6), FfprobeClient.PickKeyframe(csv, TimeSpan.FromSeconds(6.5)));
        Assert.Null(FfprobeClient.PickKeyframe("", TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void L_analyse_ffprobe_compte_les_flux_et_ignore_les_pochettes()
    {
        const string json = """
        {
          "streams": [
            { "index": 0, "codec_type": "video", "codec_name": "h264", "start_time": "0.000000", "duration": "20.0", "disposition": { "attached_pic": 0 }, "color_transfer": "smpte2084" },
            { "index": 1, "codec_type": "audio", "codec_name": "aac", "start_time": "0.021333" },
            { "index": 2, "codec_type": "audio", "codec_name": "aac", "start_time": "0.000000" },
            { "index": 3, "codec_type": "video", "codec_name": "mjpeg", "disposition": { "attached_pic": 1 } }
          ],
          "format": { "duration": "20.500000", "start_time": "1.400000" }
        }
        """;
        var probe = FfprobeClient.Parse(json);
        Assert.Equal(1, probe.VideoStreamCount);
        Assert.Equal(2, probe.AudioStreamCount);
        Assert.Equal(20.5, probe.Duration.TotalSeconds, 3);
        Assert.Equal(1.4, probe.StartTime.TotalSeconds, 3);
        Assert.True(probe.IsHdr);
        Assert.Equal(21.333, probe.StreamStartSpread.TotalMilliseconds, 1);
    }
}
