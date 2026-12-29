namespace Server.MirForms.VisualMapInfo.Class
{
    public class ReadMap
    {
        public int Width, Height, MonsterCount;
        public Cell[,] Cells;
        public long LightningTime, FireTime;
        public Bitmap clippingZone;
        public string mapFormat, mapFile;
        internal string LoadError { get; private set; }

        private static byte FindType(byte[] input) => MapFileFormat.Detect(input);

        private void LoadMapCellsv0(byte[] fileBytes)
        {
            int offSet = 0;
            Width = BitConverter.ToInt16(fileBytes, offSet);
            offSet += 2;
            Height = BitConverter.ToInt16(fileBytes, offSet);
            Cells = new Cell[Width, Height];

            offSet = 52;

            clippingZone = new Bitmap(Width, Height);

            LockBitmap BitLock = new LockBitmap(clippingZone);
            BitLock.LockBits();

            for (int x = 0; x < Width; x++)
                for (int y = 0; y < Height; y++)
                {
                    if (Cells[x, y] == null)
                        BitLock.SetPixel(x, y, Color.WhiteSmoke);

                    if ((BitConverter.ToInt16(fileBytes, offSet) & 0x8000) != 0)
                        BitLock.SetPixel(x, y, Color.Black);

                    offSet += 2;

                    if ((BitConverter.ToInt16(fileBytes, offSet) & 0x8000) != 0)
                        BitLock.SetPixel(x, y, Color.Black);

                    offSet += 10;
                }
            BitLock.UnlockBits();
        }

        private void LoadMapCellsv1(byte[] fileBytes)
        {
            int offSet = 21;

            int w = BitConverter.ToInt16(fileBytes, offSet);
            offSet += 2;
            int xor = BitConverter.ToInt16(fileBytes, offSet);
            offSet += 2;
            int h = BitConverter.ToInt16(fileBytes, offSet);
            Width = w ^ xor;
            Height = h ^ xor;
            Cells = new Cell[Width, Height];

            offSet = 54;

            clippingZone = new Bitmap(Width, Height);

            for (int x = 0; x < Width; x++)
                for (int y = 0; y < Height; y++)
                {
                    if (Cells[x, y] == null)
                        clippingZone.SetPixel(x, y, Color.WhiteSmoke);

                    if (((BitConverter.ToInt32(fileBytes, offSet) ^ 0xAA38AA38) & 0x20000000) != 0)
                        clippingZone.SetPixel(x, y, Color.Black);

                    offSet += 6;

                    if (((BitConverter.ToInt16(fileBytes, offSet) ^ xor) & 0x8000) != 0)
                        clippingZone.SetPixel(x, y, Color.Black);

                    offSet += 9;
                }
        }

        private void LoadMapCellsv2(byte[] fileBytes)
        {
            int offSet = 0;
            Width = BitConverter.ToInt16(fileBytes, offSet);
            offSet += 2;
            Height = BitConverter.ToInt16(fileBytes, offSet);
            Cells = new Cell[Width, Height];

            offSet = 52;

            clippingZone = new Bitmap(Width, Height);

            for (int x = 0; x < Width; x++)
                for (int y = 0; y < Height; y++)
                {
                    if (Cells[x, y] == null)
                        clippingZone.SetPixel(x, y, Color.WhiteSmoke);

                    if ((BitConverter.ToInt16(fileBytes, offSet) & 0x8000) != 0)
                        clippingZone.SetPixel(x, y, Color.Black);

                    offSet += 2;

                    if ((BitConverter.ToInt16(fileBytes, offSet) & 0x8000) != 0)
                        clippingZone.SetPixel(x, y, Color.Black);

                    offSet += 12;
                }
        }

        private void LoadMapCellsv3(byte[] fileBytes)
        {
            int offSet = 0;
            Width = BitConverter.ToInt16(fileBytes, offSet);
            offSet += 2;
            Height = BitConverter.ToInt16(fileBytes, offSet);
            Cells = new Cell[Width, Height];

            offSet = 52;

            clippingZone = new Bitmap(Width, Height);

            for (int x = 0; x < Width; x++)
                for (int y = 0; y < Height; y++)
                {
                    if (Cells[x, y] == null)
                        clippingZone.SetPixel(x, y, Color.WhiteSmoke);

                    if ((BitConverter.ToInt16(fileBytes, offSet) & 0x8000) != 0)
                        clippingZone.SetPixel(x, y, Color.Black);

                    offSet += 2;

                    if ((BitConverter.ToInt16(fileBytes, offSet) & 0x8000) != 0)
                        clippingZone.SetPixel(x, y, Color.Black);

                    offSet += 34;
                }
        }

        private void LoadMapCellsv4(byte[] fileBytes)
        {
            int offSet = 31;
            int w = BitConverter.ToInt16(fileBytes, offSet);
            offSet += 2;
            int xor = BitConverter.ToInt16(fileBytes, offSet);
            offSet += 2;
            int h = BitConverter.ToInt16(fileBytes, offSet);
            Width = w ^ xor;
            Height = h ^ xor;
            Cells = new Cell[Width, Height];

            offSet = 64;

            clippingZone = new Bitmap(Width, Height);

            for (int x = 0; x < Width; x++)
                for (int y = 0; y < Height; y++)
                {
                    if (Cells[x, y] == null)
                        clippingZone.SetPixel(x, y, Color.WhiteSmoke);

                    if ((BitConverter.ToInt16(fileBytes, offSet) & 0x8000) != 0)
                        clippingZone.SetPixel(x, y, Color.Black);

                    offSet += 2;

                    if ((BitConverter.ToInt16(fileBytes, offSet) & 0x8000) != 0)
                        clippingZone.SetPixel(x, y, Color.Black);

                    offSet += 10;
                }
        }

        private void LoadMapCellsv5(byte[] fileBytes)
        {
            int offSet = 22;
            Width = BitConverter.ToInt16(fileBytes, offSet);
            offSet += 2;
            Height = BitConverter.ToInt16(fileBytes, offSet);
            Cells = new Cell[Width, Height];

            offSet = 28 + (3 * ((Width / 2) + (Width % 2)) * (Height / 2));

            clippingZone = new Bitmap(Width, Height);

            for (int x = 0; x < Width; x++)
                for (int y = 0; y < Height; y++)
                {
                    if ((fileBytes[offSet] & 0x01) != 1)
                        clippingZone.SetPixel(x, y, Color.Black);

                    else if ((fileBytes[offSet] & 0x02) != 2)
                        clippingZone.SetPixel(x, y, Color.Black);

                    else
                        clippingZone.SetPixel(x, y, Color.WhiteSmoke);

                    offSet += 14;
                }
        }

        private void LoadMapCellsv6(byte[] fileBytes)
        {
            int offSet = 16;
            Width = BitConverter.ToInt16(fileBytes, offSet);
            offSet += 2;
            Height = BitConverter.ToInt16(fileBytes, offSet);
            Cells = new Cell[Width, Height];

            offSet = 40;

            clippingZone = new Bitmap(Width, Height);

            for (int x = 0; x < Width; x++)
                for (int y = 0; y < Height; y++)
                {
                    if ((fileBytes[offSet] & 0x01) != 1)
                        clippingZone.SetPixel(x, y, Color.Black);

                    else if ((fileBytes[offSet] & 0x02) != 2)
                        clippingZone.SetPixel(x, y, Color.Black);

                    else
                        clippingZone.SetPixel(x, y, Color.WhiteSmoke);

                    offSet += 20;
                }
        }

        private void LoadMapCellsv7(byte[] fileBytes)
        {
            int offSet = 21;
            Width = BitConverter.ToInt16(fileBytes, offSet);
            offSet += 4;
            Height = BitConverter.ToInt16(fileBytes, offSet);
            Cells = new Cell[Width, Height];

            offSet = 54;

            clippingZone = new Bitmap(Width, Height);

            for (int x = 0; x < Width; x++)
                for (int y = 0; y < Height; y++)
                {
                    if ((BitConverter.ToInt16(fileBytes, offSet) & 0x8000) != 0)
                        clippingZone.SetPixel(x, y, Color.Black);

                    offSet += 2;

                    if ((BitConverter.ToInt16(fileBytes, offSet) & 0x8000) != 0)
                        clippingZone.SetPixel(x, y, Color.Black);

                    if (Cells[x, y] == null)
                        clippingZone.SetPixel(x, y, Color.WhiteSmoke);

                    offSet += 13;
                }
        }

        private void LoadMapCellsv100(byte[] fileBytes)
        {
            int offSet = 4;

            if ((fileBytes[0] != 1) || (fileBytes[1] != 0)) return;//only support version 1 atm;

            Width = BitConverter.ToInt16(fileBytes, offSet);
            offSet += 2;
            Height = BitConverter.ToInt16(fileBytes, offSet);
            Cells = new Cell[Width, Height];

            offSet = 8;

            clippingZone = new Bitmap(Width, Height);

            for (int x = 0; x < Width; x++)
                for (int y = 0; y < Height; y++)
                {
                    offSet += 2;

                    if (Cells[x, y] == null)
                        clippingZone.SetPixel(x, y, Color.WhiteSmoke);

                    if ((BitConverter.ToInt16(fileBytes, offSet) & 0x8000) != 0)
                        clippingZone.SetPixel(x, y, Color.Black);

                    offSet += 10;

                    if ((BitConverter.ToInt16(fileBytes, offSet) & 0x8000) != 0)
                        clippingZone.SetPixel(x, y, Color.Black);

                    offSet += 14;
                }
        }

        public void Load()
        {
            LoadError = null;
            try
            {
                if (File.Exists(Path.Combine("Maps", mapFile + ".map")))
                {
                    byte[] fileBytes = File.ReadAllBytes(Path.Combine("Maps", mapFile + ".map"));

                    switch (FindType(fileBytes))
                    {
                        case 0:
                            LoadMapCellsv0(fileBytes);
                            // 保留原有的预览名称，Shortys 也使用同一套 12 字节格子。
                            mapFormat = fileBytes[0] == 0xC8 && fileBytes[2] == 0xC8 && fileBytes[4] == 0x0D
                                ? "Shortys" : "?";
                            break;

                        case 1:
                            LoadMapCellsv1(fileBytes);
                            mapFormat = "WEMADE 2010";
                            break;

                        case 2:
                            LoadMapCellsv2(fileBytes);
                            mapFormat = "Old SHANDA";
                            break;

                        case 3:
                            LoadMapCellsv3(fileBytes);
                            mapFormat = "SHANDA 2012";
                            break;

                        case 4:
                            LoadMapCellsv4(fileBytes);
                            mapFormat = "WEMADE Mir 2";
                            break;

                        case 5:
                            LoadMapCellsv5(fileBytes);
                            mapFormat = "WEMADE Mir 3";
                            break;

                        case 6:
                            LoadMapCellsv6(fileBytes);
                            mapFormat = "SHANDA Mir 3";
                            break;

                        case 7:
                            LoadMapCellsv7(fileBytes);
                            mapFormat = "Heroes";
                            break;

                        case 100:
                            LoadMapCellsv100(fileBytes);
                            mapFormat = "C#";
                            break;
                    }
                }
            }

            catch (Exception error)
            {
                clippingZone?.Dispose();
                clippingZone = null;
                LoadError = $"读取地图 Maps/{mapFile}.map 失败，{error.Message}";
                MessageQueue.Instance.Enqueue(LoadError);
            }

            VisualizerGlobal.ClippingMap = clippingZone;
        }

        public Cell GetCell(Point location)
        {
            return Cells[location.X, location.Y];
        }

        public Cell GetCell(int x, int y)
        {
            return Cells[x, y];
        }
    }

    public class Cell
    {
        public static readonly Cell HighWall;
        public static readonly Cell LowWall;
    }
}
