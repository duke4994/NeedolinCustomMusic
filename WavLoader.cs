using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace NeedolinCustomMusic;

/// <summary>
/// 极简 WAV（RIFF PCM / IEEE float）解码器，直接创建 Unity AudioClip。
/// 支持 8/16/24/32 位整数 PCM 与 32 位浮点，单声道/多声道，WAVE_FORMAT_EXTENSIBLE。
/// </summary>
public static class WavLoader
{
    /// <summary>对单个采样应用音量倍率；大于 100% 时使用柔性限幅，避免直接硬削波。</summary>
    public static float BoostSample(float sample, float gain)
    {
        if (gain <= 1.0001f)
        {
            return sample;
        }

        float scaled = sample * gain;
        const float knee = 0.80f;
        float abs = Math.Abs(scaled);
        if (abs <= knee)
        {
            return scaled;
        }

        float sign = scaled < 0f ? -1f : 1f;
        float limited = knee + (1f - knee) * (float)Math.Tanh((abs - knee) / (1f - knee));
        return sign * limited;
    }

    public static AudioClip Load(string path, string clipName, float gain = 1f)
    {
        byte[] data = File.ReadAllBytes(path);
        if (data.Length < 44 ||
            Encoding.ASCII.GetString(data, 0, 4) != "RIFF" ||
            Encoding.ASCII.GetString(data, 8, 4) != "WAVE")
        {
            throw new InvalidDataException("不是有效的 RIFF/WAVE 文件");
        }

        int formatTag = 0;
        int channels = 0;
        int sampleRate = 0;
        int bitsPerSample = 0;
        int dataOffset = -1;
        int dataSize = 0;

        int pos = 12;
        while (pos + 8 <= data.Length)
        {
            string chunkId = Encoding.ASCII.GetString(data, pos, 4);
            int chunkSize = BitConverter.ToInt32(data, pos + 4);
            int body = pos + 8;

            if (chunkId == "fmt " && chunkSize >= 16 && body + 16 <= data.Length)
            {
                formatTag = BitConverter.ToUInt16(data, body);
                channels = BitConverter.ToUInt16(data, body + 2);
                sampleRate = BitConverter.ToInt32(data, body + 4);
                bitsPerSample = BitConverter.ToUInt16(data, body + 14);

                // WAVE_FORMAT_EXTENSIBLE：真实格式位于 SubFormat GUID 的前两个字节
                if (formatTag == 0xFFFE && chunkSize >= 40 && body + 26 <= data.Length)
                {
                    formatTag = BitConverter.ToUInt16(data, body + 24);
                }
            }
            else if (chunkId == "data")
            {
                dataOffset = body;
                dataSize = chunkSize;
                if (dataSize <= 0 || dataOffset + dataSize > data.Length)
                {
                    dataSize = data.Length - dataOffset;
                }
                break;
            }

            if (chunkSize < 0)
            {
                break;
            }
            pos = body + chunkSize + (chunkSize & 1);
        }

        if (dataOffset < 0 || dataSize <= 0)
        {
            throw new InvalidDataException("WAV 中缺少 data 块");
        }
        if (channels <= 0 || sampleRate <= 0)
        {
            throw new InvalidDataException($"WAV 头部无效（channels={channels}, sampleRate={sampleRate}）");
        }

        bool isFloat = formatTag == 3;
        bool isPcm = formatTag == 1;
        if (!isPcm && !isFloat)
        {
            throw new InvalidDataException($"不支持的 WAV 编码格式：{formatTag}");
        }
        if (bitsPerSample != 8 && bitsPerSample != 16 && bitsPerSample != 24 && bitsPerSample != 32)
        {
            throw new InvalidDataException($"不支持的 WAV 位深：{bitsPerSample}");
        }
        if (isFloat && bitsPerSample != 32)
        {
            throw new InvalidDataException($"不支持的浮点 WAV 位深：{bitsPerSample}");
        }

        int bytesPerSample = bitsPerSample / 8;
        int totalSamples = dataSize / bytesPerSample;
        int frames = totalSamples / channels;
        if (frames <= 0)
        {
            throw new InvalidDataException("WAV 不含音频采样");
        }

        float[] samples = new float[frames * channels];

        if (isFloat)
        {
            for (int i = 0; i < samples.Length; i++)
            {
                samples[i] = BitConverter.ToSingle(data, dataOffset + i * 4);
            }
        }
        else
        {
            switch (bitsPerSample)
            {
                case 8:
                    for (int i = 0; i < samples.Length; i++)
                    {
                        samples[i] = (data[dataOffset + i] - 128) / 128f;
                    }
                    break;

                case 16:
                    for (int i = 0; i < samples.Length; i++)
                    {
                        int o = dataOffset + i * 2;
                        short v = (short)(data[o] | (data[o + 1] << 8));
                        samples[i] = v / 32768f;
                    }
                    break;

                case 24:
                    for (int i = 0; i < samples.Length; i++)
                    {
                        int o = dataOffset + i * 3;
                        int v = data[o] | (data[o + 1] << 8) | (data[o + 2] << 16);
                        if ((v & 0x800000) != 0)
                        {
                            v -= 0x1000000;
                        }
                        samples[i] = v / 8388608f;
                    }
                    break;

                case 32:
                    for (int i = 0; i < samples.Length; i++)
                    {
                        int v = BitConverter.ToInt32(data, dataOffset + i * 4);
                        samples[i] = v / 2147483648f;
                    }
                    break;
            }
        }

        if (gain > 1.0001f)
        {
            for (int i = 0; i < samples.Length; i++)
            {
                samples[i] = BoostSample(samples[i], gain);
            }
        }

        AudioClip clip = AudioClip.Create(clipName, frames, channels, sampleRate, false);
        if (clip == null)
        {
            throw new InvalidOperationException("AudioClip.Create 失败");
        }
        if (!clip.SetData(samples, 0))
        {
            UnityEngine.Object.Destroy(clip);
            throw new InvalidOperationException("AudioClip.SetData 失败");
        }
        return clip;
    }
}
