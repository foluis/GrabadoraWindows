using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Captura.DotNet;

internal static class MeetingMix
{
    // Each source peaks at 45% so even full-scale signals in phase stay below clipping.
    private const float SourceGain = 0.45f;

    public static string Write(string microphonePath, string outputPath, string mixPath, bool uniqueName)
    {
        using var microphone = new WaveFileReader(microphonePath);
        using var output = new WaveFileReader(outputPath);
        if (microphone.SampleCount != output.SampleCount)
            throw new InvalidDataException("Las pistas tienen distinta duración.");

        var microphoneStereo = new MonoToStereoSampleProvider(microphone.ToSampleProvider());
        var mixer = new MixingSampleProvider(new ISampleProvider[]
        {
            new VolumeSampleProvider(microphoneStereo) { Volume = SourceGain },
            new VolumeSampleProvider(output.ToSampleProvider()) { Volume = SourceGain },
        });

        var extension = Path.GetExtension(mixPath);
        var temporaryPath = Path.Combine(Path.GetDirectoryName(mixPath)!, $".reunion-{Guid.NewGuid():N}.tmp{extension}");
        try
        {
            if (extension.Equals(".flac", StringComparison.OrdinalIgnoreCase))
                MediaFoundationEncoder.EncodeToFlac(new SampleToWaveProvider16(mixer), temporaryPath);
            else
                WaveFileWriter.CreateWaveFile16(temporaryPath, mixer);

            var candidate = mixPath;
            for (var suffix = 2; ; suffix++)
            {
                try
                {
                    File.Move(temporaryPath, candidate);
                    return candidate;
                }
                catch (IOException) when (uniqueName && File.Exists(candidate))
                {
                    candidate = $"{Path.ChangeExtension(mixPath, null)}_{suffix}{extension}";
                }
            }
        }
        finally
        {
            // File.Delete is a no-op if the move succeeded.
            File.Delete(temporaryPath);
        }
    }
}
