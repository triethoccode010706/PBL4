using System.Buffers.Binary;

namespace Shared.Protocol
{
    public static class UdpScreenPacket
    {
        public const int HeaderSize = 12;
        public const int MaxPayloadSize = 1200;

        public readonly record struct Header(
            uint FrameId,
            int FrameLength,
            ushort ChunkIndex,
            ushort TotalChunks);

        public static IReadOnlyList<byte[]> SplitFrame(
            uint frameId,
            byte[] jpegBytes)
        {
            ArgumentNullException.ThrowIfNull(jpegBytes);

            if (jpegBytes.Length == 0)
            {
                throw new ArgumentException(
                    "JPEG frame không được rỗng.",
                    nameof(jpegBytes));
            }

            int totalChunks =
                (jpegBytes.Length + MaxPayloadSize - 1) / MaxPayloadSize;

            if (totalChunks > ushort.MaxValue)
            {
                throw new ArgumentException(
                    "JPEG frame vượt quá số chunk tối đa.",
                    nameof(jpegBytes));
            }

            var packets = new List<byte[]>(totalChunks);

            for (int chunkIndex = 0; chunkIndex < totalChunks; chunkIndex++)
            {
                int offset = chunkIndex * MaxPayloadSize;
                int payloadLength = Math.Min(
                    MaxPayloadSize,
                    jpegBytes.Length - offset);

                byte[] packet = new byte[HeaderSize + payloadLength];
                Span<byte> header = packet.AsSpan(0, HeaderSize);

                BinaryPrimitives.WriteUInt32LittleEndian(
                    header[0..4],
                    frameId);
                BinaryPrimitives.WriteInt32LittleEndian(
                    header[4..8],
                    jpegBytes.Length);
                BinaryPrimitives.WriteUInt16LittleEndian(
                    header[8..10],
                    (ushort)chunkIndex);
                BinaryPrimitives.WriteUInt16LittleEndian(
                    header[10..12],
                    (ushort)totalChunks);

                jpegBytes.AsSpan(offset, payloadLength)
                    .CopyTo(packet.AsSpan(HeaderSize));

                packets.Add(packet);
            }

            return packets;
        }

        public static bool TryParse(
            ReadOnlySpan<byte> packet,
            out Header header)
        {
            header = default;

            if (packet.Length < HeaderSize)
            {
                return false;
            }

            uint frameId = BinaryPrimitives.ReadUInt32LittleEndian(
                packet[0..4]);
            int frameLength = BinaryPrimitives.ReadInt32LittleEndian(
                packet[4..8]);
            ushort chunkIndex = BinaryPrimitives.ReadUInt16LittleEndian(
                packet[8..10]);
            ushort totalChunks = BinaryPrimitives.ReadUInt16LittleEndian(
                packet[10..12]);

            if (frameLength <= 0 ||
                totalChunks == 0 ||
                chunkIndex >= totalChunks)
            {
                return false;
            }

            int payloadLength = packet.Length - HeaderSize;
            if (payloadLength <= 0 || payloadLength > MaxPayloadSize)
            {
                return false;
            }

            int expectedChunks =
                (frameLength + MaxPayloadSize - 1) / MaxPayloadSize;

            if (expectedChunks != totalChunks ||
                (chunkIndex < totalChunks - 1 &&
                    payloadLength != MaxPayloadSize) ||
                (chunkIndex == totalChunks - 1 &&
                    payloadLength != frameLength -
                        (MaxPayloadSize * (totalChunks - 1))))
            {
                return false;
            }

            header = new Header(
                frameId,
                frameLength,
                chunkIndex,
                totalChunks);
            return true;
        }
    }
}
