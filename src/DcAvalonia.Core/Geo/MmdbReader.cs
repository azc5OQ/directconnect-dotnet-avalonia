using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace DcAvalonia.Core.Geo;

/// <summary>
/// Class that reads a MaxMind DB file (.mmdb) held in memory and finds the record for an IP address.
/// It follows the MaxMind DB format 2.0 and reads databases from MaxMind and DB-IP.
/// </summary>
public sealed class MmdbReader
{
    /// <summary>
    /// Number of zero bytes between the search tree and the data section.
    /// </summary>
    private const Int32 DataSectionSeparatorSize = 16;

    /// <summary>
    /// Number of bytes at the end of the file that hold the metadata marker.
    /// </summary>
    private const Int32 MetadataSearchSize = 128 * 1024;

    /// <summary>
    /// Data type code that says the type is in the next byte.
    /// </summary>
    private const Int32 TypeExtended = 0;

    /// <summary>
    /// Data type code of a pointer to another value.
    /// </summary>
    private const Int32 TypePointer = 1;

    /// <summary>
    /// Data type code of a UTF-8 string.
    /// </summary>
    private const Int32 TypeString = 2;

    /// <summary>
    /// Data type code of a 64-bit floating point number.
    /// </summary>
    private const Int32 TypeDouble = 3;

    /// <summary>
    /// Data type code of raw bytes.
    /// </summary>
    private const Int32 TypeBytes = 4;

    /// <summary>
    /// Data type code of a 16-bit unsigned number.
    /// </summary>
    private const Int32 TypeUint16 = 5;

    /// <summary>
    /// Data type code of a 32-bit unsigned number.
    /// </summary>
    private const Int32 TypeUint32 = 6;

    /// <summary>
    /// Data type code of a map with string keys.
    /// </summary>
    private const Int32 TypeMap = 7;

    /// <summary>
    /// Data type code of a 32-bit signed number.
    /// </summary>
    private const Int32 TypeInt32 = 8;

    /// <summary>
    /// Data type code of a 64-bit unsigned number.
    /// </summary>
    private const Int32 TypeUint64 = 9;

    /// <summary>
    /// Data type code of a 128-bit unsigned number.
    /// </summary>
    private const Int32 TypeUint128 = 10;

    /// <summary>
    /// Data type code of a list.
    /// </summary>
    private const Int32 TypeArray = 11;

    /// <summary>
    /// Data type code of a boolean.
    /// </summary>
    private const Int32 TypeBoolean = 14;

    /// <summary>
    /// Data type code of a 32-bit floating point number.
    /// </summary>
    private const Int32 TypeFloat = 15;

    /// <summary>
    /// Constructor that reads the metadata and checks the layout of the search tree.
    /// </summary>
    public MmdbReader(Byte[] data)
    {
        this._data = data;
        Int32 metadataStart = MmdbReader.FindMetadataStart(data);
        if (metadataStart < 0)
        {
            throw new InvalidDataException("The file has no MaxMind DB metadata.");
        }
        Int32 offset = 0;
        Dictionary<String, Object?>? metadata = this.Decode(ref offset, metadataStart) as Dictionary<String, Object?>;
        if (metadata == null)
        {
            throw new InvalidDataException("The MaxMind DB metadata is not a map.");
        }
        this.NodeCount = MmdbReader.ReadNumber(metadata, "node_count");
        this.RecordSize = MmdbReader.ReadNumber(metadata, "record_size");
        this.IpVersion = MmdbReader.ReadNumber(metadata, "ip_version");
        this.DatabaseType = metadata.GetValueOrDefault("database_type") as String ?? String.Empty;
        Int64 buildEpoch = MmdbReader.ReadNumber(metadata, "build_epoch");
        this.BuildDate = DateTimeOffset.FromUnixTimeSeconds(buildEpoch).UtcDateTime;
        bool validRecordSize = this.RecordSize == 24 || this.RecordSize == 28 || this.RecordSize == 32;
        if (!validRecordSize)
        {
            throw new InvalidDataException($"Unsupported MaxMind DB record size {this.RecordSize}.");
        }
        this._nodeByteSize = this.RecordSize / 4;
        Int64 treeSize = (Int64)this._nodeByteSize * this.NodeCount;
        this._dataSectionStart = (Int32)(treeSize + MmdbReader.DataSectionSeparatorSize);
        if (this._dataSectionStart > metadataStart)
        {
            throw new InvalidDataException("The MaxMind DB search tree is larger than the file.");
        }
        this._ipv4Start = this.FindIpv4Start();
    }

    /// <summary>
    /// Method that returns the record for an IP address, or null when the database has none.
    /// Records are maps, lists, strings, numbers and booleans.
    /// </summary>
    public Object? Find(IPAddress address)
    {
        Int32 dataOffset = this.FindDataOffset(address);
        if (dataOffset < 0)
        {
            return null;
        }
        Int32 offset = dataOffset;
        return this.Decode(ref offset, this._dataSectionStart);
    }

    /// <summary>
    /// Method that returns the offset of the record for an IP address inside the data section, or -1 when the database has none.
    /// Addresses that share one record share the offset, so callers can cache decoded records by it.
    /// </summary>
    public Int32 FindDataOffset(IPAddress address)
    {
        IPAddress plain = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        Byte[] bytes = plain.GetAddressBytes();
        bool isIpv4 = plain.AddressFamily == AddressFamily.InterNetwork;
        if (!isIpv4 && this.IpVersion == 4)
        {
            return -1;
        }
        Int64 node = isIpv4 ? this._ipv4Start : 0;
        Int32 bitCount = bytes.Length * 8;
        for (Int32 bit = 0; bit < bitCount && node < this.NodeCount; bit++)
        {
            Int32 value = (bytes[bit >> 3] >> (7 - (bit & 7))) & 1;
            node = this.ReadRecord(node, value);
        }
        if (node <= this.NodeCount)
        {
            return -1;
        }
        Int64 offset = node - this.NodeCount - MmdbReader.DataSectionSeparatorSize;
        return offset < 0 || offset >= this._data.Length - this._dataSectionStart ? -1 : (Int32)offset;
    }

    /// <summary>
    /// Method that decodes the record at an offset inside the data section.
    /// </summary>
    public Object? DecodeAt(Int32 dataOffset)
    {
        Int32 offset = dataOffset;
        return this.Decode(ref offset, this._dataSectionStart);
    }

    /// <summary>
    /// Method that follows 96 zero bits from the root, which is where IPv4 addresses start in an IPv6 tree.
    /// </summary>
    private Int64 FindIpv4Start()
    {
        if (this.IpVersion == 4)
        {
            return 0;
        }
        Int64 node = 0;
        for (Int32 bit = 0; bit < 96 && node < this.NodeCount; bit++)
        {
            node = this.ReadRecord(node, 0);
        }
        return node;
    }

    /// <summary>
    /// Method that reads the left (0) or right (1) record of a node in the search tree.
    /// </summary>
    private Int64 ReadRecord(Int64 node, Int32 side)
    {
        Int32 start = (Int32)(node * this._nodeByteSize);
        ReadOnlySpan<Byte> bytes = this._data.AsSpan(start, this._nodeByteSize);
        switch (this.RecordSize)
        {
            case 24:
                return side == 0 ? MmdbReader.ReadUnsigned(bytes.Slice(0, 3)) : MmdbReader.ReadUnsigned(bytes.Slice(3, 3));
            case 28:
                // The middle byte holds the top four bits of both records.
                Int64 left = ((Int64)(bytes[3] & 0xF0) << 20) | MmdbReader.ReadUnsigned(bytes.Slice(0, 3));
                Int64 right = ((Int64)(bytes[3] & 0x0F) << 24) | MmdbReader.ReadUnsigned(bytes.Slice(4, 3));
                return side == 0 ? left : right;
            default:
                return side == 0 ? MmdbReader.ReadUnsigned(bytes.Slice(0, 4)) : MmdbReader.ReadUnsigned(bytes.Slice(4, 4));
        }
    }

    /// <summary>
    /// Method that decodes one value. The offset is relative to the section start and moves past the value.
    /// </summary>
    private Object? Decode(ref Int32 offset, Int32 sectionStart)
    {
        Byte control = this.ReadByte(ref offset, sectionStart);
        Int32 type = control >> 5;
        if (type == MmdbReader.TypePointer)
        {
            Int32 target = this.ReadPointer(control, ref offset, sectionStart);
            return this.Decode(ref target, sectionStart);
        }
        if (type == MmdbReader.TypeExtended)
        {
            type = 7 + this.ReadByte(ref offset, sectionStart);
        }
        Int32 size = this.ReadSize(control, ref offset, sectionStart);
        switch (type)
        {
            case MmdbReader.TypeString:
                String text = Encoding.UTF8.GetString(this._data, sectionStart + offset, size);
                offset += size;
                return text;
            case MmdbReader.TypeDouble:
                Double number = BinaryPrimitives.ReadDoubleBigEndian(this._data.AsSpan(sectionStart + offset, 8));
                offset += 8;
                return number;
            case MmdbReader.TypeFloat:
                Single single = BinaryPrimitives.ReadSingleBigEndian(this._data.AsSpan(sectionStart + offset, 4));
                offset += 4;
                return (Double)single;
            case MmdbReader.TypeBytes:
            case MmdbReader.TypeUint128:
                Byte[] raw = this._data.AsSpan(sectionStart + offset, size).ToArray();
                offset += size;
                return raw;
            case MmdbReader.TypeUint16:
            case MmdbReader.TypeUint32:
            case MmdbReader.TypeUint64:
                Int64 unsigned = MmdbReader.ReadUnsigned(this._data.AsSpan(sectionStart + offset, size));
                offset += size;
                return unsigned;
            case MmdbReader.TypeInt32:
                Int64 signed = (Int32)MmdbReader.ReadUnsigned(this._data.AsSpan(sectionStart + offset, size));
                offset += size;
                return signed;
            case MmdbReader.TypeMap:
                Dictionary<String, Object?> map = new(size, StringComparer.Ordinal);
                for (Int32 index = 0; index < size; index++)
                {
                    String key = this.Decode(ref offset, sectionStart) as String ?? String.Empty;
                    map[key] = this.Decode(ref offset, sectionStart);
                }
                return map;
            case MmdbReader.TypeArray:
                List<Object?> list = new(size);
                for (Int32 index = 0; index < size; index++)
                {
                    list.Add(this.Decode(ref offset, sectionStart));
                }
                return list;
            case MmdbReader.TypeBoolean:
                return size != 0;
            default:
                throw new InvalidDataException($"Unsupported MaxMind DB data type {type}.");
        }
    }

    /// <summary>
    /// Method that reads the target of a pointer. The size bits of the control byte say how many bytes follow.
    /// </summary>
    private Int32 ReadPointer(Byte control, ref Int32 offset, Int32 sectionStart)
    {
        Int32 sizeBits = (control >> 3) & 0x3;
        Int32 valueBits = control & 0x7;
        ReadOnlySpan<Byte> bytes = this._data.AsSpan(sectionStart + offset, sizeBits + 1);
        offset += sizeBits + 1;
        switch (sizeBits)
        {
            case 0:
                return (valueBits << 8) | bytes[0];
            case 1:
                return ((valueBits << 16) | (bytes[0] << 8) | bytes[1]) + 2048;
            case 2:
                return ((valueBits << 24) | (bytes[0] << 16) | (bytes[1] << 8) | bytes[2]) + 526336;
            default:
                return (Int32)MmdbReader.ReadUnsigned(bytes.Slice(0, 4));
        }
    }

    /// <summary>
    /// Method that reads the payload size from the control byte and the bytes that extend it.
    /// </summary>
    private Int32 ReadSize(Byte control, ref Int32 offset, Int32 sectionStart)
    {
        Int32 size = control & 0x1F;
        switch (size)
        {
            case 29:
                return 29 + this.ReadByte(ref offset, sectionStart);
            case 30:
                Int32 two = (Int32)MmdbReader.ReadUnsigned(this._data.AsSpan(sectionStart + offset, 2));
                offset += 2;
                return 285 + two;
            case 31:
                Int32 three = (Int32)MmdbReader.ReadUnsigned(this._data.AsSpan(sectionStart + offset, 3));
                offset += 3;
                return 65821 + three;
            default:
                return size;
        }
    }

    /// <summary>
    /// Method that reads one byte and moves the offset.
    /// </summary>
    private Byte ReadByte(ref Int32 offset, Int32 sectionStart)
    {
        Byte value = this._data[sectionStart + offset];
        offset++;
        return value;
    }

    /// <summary>
    /// Method that finds where the metadata starts. The metadata follows the last marker within the final 128 KiB of the file.
    /// </summary>
    private static Int32 FindMetadataStart(Byte[] data)
    {
        ReadOnlySpan<Byte> marker = [0xAB, 0xCD, 0xEF, .. "MaxMind.com"u8];
        Int32 searchStart = Math.Max(0, data.Length - MmdbReader.MetadataSearchSize);
        Int32 index = data.AsSpan(searchStart).LastIndexOf(marker);
        return index < 0 ? -1 : searchStart + index + marker.Length;
    }

    /// <summary>
    /// Method that reads a big-endian unsigned number of up to eight bytes.
    /// </summary>
    private static Int64 ReadUnsigned(ReadOnlySpan<Byte> bytes)
    {
        Int64 value = 0;
        foreach (Byte part in bytes)
        {
            value = (value << 8) | part;
        }
        return value;
    }

    /// <summary>
    /// Method that reads a number from the metadata, or 0 when it is missing.
    /// </summary>
    private static Int32 ReadNumber(Dictionary<String, Object?> metadata, String key)
    {
        Object? value = metadata.GetValueOrDefault(key);
        return value is Int64 number ? (Int32)Math.Min(number, Int32.MaxValue) : 0;
    }

    /// <summary>
    /// Number of nodes in the search tree.
    /// </summary>
    public Int32 NodeCount { get; }

    /// <summary>
    /// Size of one record in bits: 24, 28 or 32.
    /// </summary>
    public Int32 RecordSize { get; }

    /// <summary>
    /// IP version of the tree: 4 or 6.
    /// </summary>
    public Int32 IpVersion { get; }

    /// <summary>
    /// Type of the database, for example "DBIP-Country-Lite" or "GeoLite2-Country".
    /// </summary>
    public String DatabaseType { get; }

    /// <summary>
    /// Time the database was built, in UTC.
    /// </summary>
    public DateTime BuildDate { get; }

    private readonly Byte[] _data;
    private readonly Int32 _nodeByteSize;
    private readonly Int32 _dataSectionStart;
    private readonly Int64 _ipv4Start;
}
