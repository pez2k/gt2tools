using StreamExtensions;
using System.Text;

namespace GT2.StreamedMusicPatcher
{
    internal class Program
    {
        static void Main(string[] args)
        {
            if (args.Length != 2)
            {
                Console.WriteLine("Usage: GT2StreamedMusicPatcher.exe <xa-interleaver CSV file> <GT2 executable>");
                return;
            }

            try
            {
                StreamedTrack[] tracks = ParseCSV(args[0]);
                PatchExecutable(args[1], tracks);
            }
            catch (Exception exception)
            {
                Console.WriteLine(exception.Message);
            }
        }

        private static StreamedTrack[] ParseCSV(string filename)
        {
            using (FileStream csv = new(filename, FileMode.Open, FileAccess.Read))
            {
                using (StreamReader csvReader = new(csv))
                {
                    string? header = csvReader.ReadLine();

                    if (string.IsNullOrWhiteSpace(header))
                    {
                        throw new Exception("Unable to read CSV header.");
                    }

                    string[] headerColumns = header.Split(',');

                    if (headerColumns.Length != 5)
                    {
                        throw new Exception("Unexpected number of columns in CSV header.");
                    }

                    if (headerColumns[1] != "Channel")
                    {
                        throw new Exception("Could not find Channel column in CSV header - is this the correct CSV file?");
                    }

                    if (headerColumns[4] != "Beg-End_AudioSector")
                    {
                        throw new Exception("Could not find Beg-End_AudioSector column in CSV header - is this the correct CSV file?");
                    }

                    List<StreamedTrack> tracks = [];
                    int lineNumber = 1;

                    while (!csvReader.EndOfStream && lineNumber < 22)
                    {
                        lineNumber++;
                        string? line = csvReader.ReadLine();

                        if (string.IsNullOrWhiteSpace(line))
                        {
                            throw new Exception($"Unable to read CSV row {lineNumber}.");
                        }

                        string[] columns = line.Split(',');

                        if (columns.Length != 5)
                        {
                            throw new Exception($"Unexpected number of columns in CSV row {lineNumber}.");
                        }

                        if (!int.TryParse(columns[1], out int channel))
                        {
                            throw new Exception($"Unexpected format for Channel in CSV row {lineNumber}.");
                        }

                        string[] sectors = columns[4].Split('-');
                        if (sectors.Length != 2 || !uint.TryParse(sectors[0], out uint startSector) || !uint.TryParse(sectors[1], out uint endSector))
                        {
                            throw new Exception($"Unexpected format for Beg-End_AudioSector in CSV row {lineNumber}.");
                        }

                        tracks.Add(new StreamedTrack(channel, startSector, endSector));
                    }

                    return tracks.Count == 21
                        ? tracks.OrderBy(track => track.Channel).ToArray()
                        : throw new Exception($"Invalid number of tracks in CSV - exactly 21 expected.");
                }
            }
        }

        private static void PatchExecutable(string filename, StreamedTrack[] tracks)
        {
            using (FileStream file = new(filename, FileMode.Open, FileAccess.ReadWrite))
            {
                byte[] header = new byte[8];
                file.Read(header);
                if (Encoding.ASCII.GetString(header) != "PS-X EXE")
                {
                    throw new Exception("File to patch is not a PS1 executable.");
                }

                // Move close to where the pattern is expected to optimise pattern finding speed
                file.Position = 0x84F00;
                FindPattern(file);
                file.Position += 0x0C;

                foreach (StreamedTrack track in tracks)
                {
                    file.Position += 4;
                    file.WriteUInt(track.StartSector);
                    file.WriteUInt(track.EndSector);
                }
            }
        }

        // Taken directly from BinaryPatcher
        private static void FindPattern(Stream file)
        {
            byte[] pattern = [ 0x00, 0x01, 0x40, 0x01, 0x00, 0x02, 0x80, 0x02, 0x60, 0x01, 0x00, 0x00 ];
            long position = file.Position;
            int patternLength = pattern.Length;
            while (file.Position + patternLength <= file.Length)
            {
                bool matching = true;

                foreach (byte? item in pattern)
                {
                    byte currentByte = (byte)file.ReadByte();
                    if (item != null && currentByte != item)
                    {
                        matching = false;
                        break;
                    }
                }

                if (matching)
                {
                    file.Position = position;
                    return;
                }

                position++;
                file.Position = position;
            }

            throw new Exception("Could not find streamed music table in provided executable.");
        }
    }
}
