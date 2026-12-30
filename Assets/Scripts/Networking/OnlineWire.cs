using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using Strategy.Core;
using Strategy.Save;
using Strategy.Units;
using UnityEngine;

namespace Strategy.Networking
{
    [Serializable]
    internal sealed class OnlineMatchWire
    {
        public int protocol;
        public string mapId;
        public SkirmishTeamMode mode;
        public TeamType localTeam;
        public int localPlayerId;
        public List<TeamSlotSnapshot> teams = new();
    }

    [Serializable]
    internal sealed class OnlineCommandWire
    {
        public int sequence;
        public PlayerCommandType type;
        public int[] targets;
        public int target;
        public Vector3 position;
        public string asset;
        public int option;
    }

    [Serializable]
    internal sealed class OnlineReplyWire
    {
        public int sequence;
        public bool accepted;
        public string reason;
    }

    [Serializable]
    internal sealed class OnlineFrameChunk
    {
        public int sequence, index, count;
        public string body;
    }

    internal static class OnlineWire
    {
        public const int Protocol = 1;
        public const int MaxOrderTargets = 256;
        public const int MaxPacketChars = 5000;
        public const int MaxFrameChunks = 256;
        private const int MaxUncompressedBytes = 4 * 1024 * 1024;

        public static string Pack(string json)
        {
            var bytes = Encoding.UTF8.GetBytes(json);
            if (bytes.Length > MaxUncompressedBytes) throw new InvalidDataException("Online frame too large.");
            using var output = new MemoryStream();
            using (var gzip = new GZipStream(output, System.IO.Compression.CompressionLevel.Fastest, true))
                gzip.Write(bytes, 0, bytes.Length);
            return Convert.ToBase64String(output.ToArray());
        }

        public static string Unpack(string packed)
        {
            using var input = new MemoryStream(Convert.FromBase64String(packed));
            using var gzip = new GZipStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            byte[] buffer = new byte[8192];
            int count;
            while ((count = gzip.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (output.Length + count > MaxUncompressedBytes)
                    throw new InvalidDataException("Online frame exceeded limit.");
                output.Write(buffer, 0, count);
            }
            return Encoding.UTF8.GetString(output.ToArray());
        }
    }
}
