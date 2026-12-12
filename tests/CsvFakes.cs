using System;
using System.IO;
using System.Text;
using Microsoft.VisualBasic.FileIO;

public sealed class BetterList<T>
{
    public T[] buffer = Array.Empty<T>();
    public int size;
}

public sealed class ByteReader
{
    private readonly TextFieldParser parser;

    public ByteReader(byte[] data)
    {
        parser = new TextFieldParser(new MemoryStream(data), Encoding.UTF8);
        parser.SetDelimiters(",");
        parser.HasFieldsEnclosedInQuotes = true;
        parser.TrimWhiteSpace = false;
    }

    public BetterList<string>? ReadCSV()
    {
        if (parser.EndOfData)
        {
            parser.Dispose();
            return null;
        }
        string[] fields = parser.ReadFields()!;
        return new BetterList<string> { buffer = fields, size = fields.Length };
    }
}
