using System;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

[assembly: AssemblyTitle("Bateria do DualSense")]
[assembly: AssemblyDescription("Indicador de bateria do controle DualSense por USB ou Bluetooth")]

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        bool firstInstance;
        using (var instance = new Mutex(false, @"Local\Codex.DualSenseBattery", out firstInstance))
        {
            if (!firstInstance)
                return;

            Application.EnableVisualStyles();
            using (var tray = new BatteryTray())
                Application.Run(tray);
        }
    }
}

internal sealed class BatteryTray : ApplicationContext
{
    private readonly NotifyIcon tray = new NotifyIcon();
    private readonly ContextMenuStrip menu = new ContextMenuStrip();
    private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    private readonly ToolStripLabel status = new ToolStripLabel();
    private readonly DualSense controller = new DualSense();
    private Task<BatteryReading> pendingRead;
    private Icon icon;
    private bool exiting;
    private bool disposed;

    public BatteryTray()
    {
        menu.Items.Add(status);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Sair", null, Exit);
        tray.ContextMenuStrip = menu;
        UpdateStatus("Consultando o controle…", null, false);
        tray.Visible = true;
        timer.Interval = 1;
        timer.Tick += Refresh;
        timer.Start();
    }

    private async void Refresh(object sender, EventArgs args)
    {
        timer.Stop();
        pendingRead = Task.Run((Func<BatteryReading>)controller.ReadBattery);
        var reading = await pendingRead;
        pendingRead = null;
        if (exiting || disposed)
            return;

        UpdateStatus(reading.Text, reading.Level, reading.Charging);
        timer.Interval = 4000;
        timer.Start();
    }

    private async void Exit(object sender, EventArgs args)
    {
        if (exiting)
            return;

        exiting = true;
        timer.Stop();
        if (pendingRead != null)
            await pendingRead;
        await Task.Run((Action)controller.ClearLight);
        ExitThread();
    }

    private void UpdateStatus(string text, int? level, bool charging)
    {
        if (status.Text == text)
            return;

        status.Text = text;
        tray.Text = "DualSense · " + text;
        var previousIcon = icon;
        icon = DrawBattery(level, charging);
        tray.Icon = icon;
        if (previousIcon != null)
            previousIcon.Dispose();
    }

    private static Icon DrawBattery(int? level, bool charging)
    {
        using (var bitmap = new Bitmap(32, 32))
        using (var graphics = Graphics.FromImage(bitmap))
        using (var outline = new Pen(Color.FromArgb(30, 33, 38), 5))
        using (var border = new Pen(level.HasValue ? Color.White : Color.Silver, 2))
        using (var fill = new SolidBrush(level.GetValueOrDefault() <= 1 ? Color.Gold : Color.MediumSpringGreen))
        {
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            graphics.DrawRectangle(outline, 3, 8, 23, 16);
            graphics.DrawLine(outline, 28, 13, 28, 19);
            graphics.DrawRectangle(border, 3, 8, 23, 16);
            graphics.DrawLine(border, 28, 13, 28, 19);
            if (level.HasValue)
                graphics.FillRectangle(fill, 6, 11, 17 * (level.Value + 1) / 11, 10);
            if (charging)
            {
                var bolt = new[] {
                    new Point(17, 5), new Point(9, 18), new Point(15, 18),
                    new Point(13, 27), new Point(22, 14), new Point(16, 14)
                };
                using (var boltOutline = new Pen(Color.FromArgb(30, 33, 38), 2))
                {
                    graphics.FillPolygon(Brushes.Gold, bolt);
                    graphics.DrawPolygon(boltOutline, bolt);
                }
            }

            using (var handle = new SafeIconHandle(bitmap.GetHicon()))
            using (var borrowedIcon = Icon.FromHandle(handle.DangerousGetHandle()))
                return (Icon)borrowedIcon.Clone();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !disposed)
        {
            disposed = true;
            timer.Dispose();
            tray.Dispose();
            menu.Dispose();
            if (icon != null)
                icon.Dispose();
        }
        base.Dispose(disposing);
    }

    private sealed class SafeIconHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public SafeIconHandle(IntPtr icon) : base(true)
        {
            SetHandle(icon);
        }

        protected override bool ReleaseHandle()
        {
            return DestroyIcon(handle) != 0;
        }

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern int DestroyIcon(IntPtr icon);
    }
}

internal sealed class BatteryReading
{
    public readonly string Text;
    public readonly int? Level;
    public readonly bool Charging;

    public BatteryReading(string text, int? level = null, bool charging = false)
    {
        Text = text;
        Level = level;
        Charging = charging;
    }
}

internal sealed class DualSense
{
    private const string UsbInterface = @"\\?\hid#vid_054c&pid_0ce6&mi_03#";
    private static readonly Guid HidClass = new Guid("4d1e55b2-f16f-11cf-88cb-001111000030");
    private const uint PresentInterfaces = 0;
    private const uint GenericRead = 0x80000000;
    private const uint GenericWrite = 0x40000000;
    private const uint ShareReadWrite = 3;
    private const uint OpenExisting = 3;
    private const uint FileFlagOverlapped = 0x40000000;
    private const int ErrorIoPending = 997;
    private const int WaitTimeout = 258;
    private const int UsbInputReportLength = 64;
    private const byte DefaultInputReportId = 0x01;
    private const int UsbBatteryOffset = 53;
    private const int BluetoothInputReportLength = 78;
    private const byte BluetoothInputReportId = 0x31;
    private const int BluetoothBatteryOffset = 54;
    private const byte BluetoothInputCrcSeed = 0xA1;
    private const byte FirmwareFeatureReportId = 0x20;
    private const int FirmwareFeatureReportLength = 64;
    private const int HidStatusSuccess = 0x00110000;
    private const int UsbOutputReportLength = 48;
    private const byte UsbOutputReportId = 0x02;
    private const byte LightbarControl = 1 << 2;
    private const int LightbarFlagsOffset = 2;
    private const int LightbarRedOffset = 45;
    private const int LightbarGreenOffset = 46;
    private string litPath;

    public BatteryReading ReadBattery()
    {
        var hidClass = HidClass;
        uint length;
        if (CM_Get_Device_Interface_List_SizeW(out length, ref hidClass, null, PresentInterfaces) != 0)
            return new BatteryReading("Falha ao consultar dispositivos");

        var interfaces = new char[length];
        if (CM_Get_Device_Interface_ListW(ref hidClass, null, interfaces, length, PresentInterfaces) != 0)
            return new BatteryReading("Falha ao consultar dispositivos");

        var paths = new string(interfaces).Split('\0');
        if (litPath != null && !Array.Exists(paths, path => SamePath(path, litPath)))
            litPath = null;

        bool found = false;
        foreach (var path in paths)
        {
            if (!path.StartsWith(UsbInterface, StringComparison.OrdinalIgnoreCase))
                continue;

            found = true;
            var battery = ReadUsbBattery(path);
            if (battery.HasValue)
            {
                var reading = DecodeBattery(battery.Value);
                UpdateLight(reading.Charging ? path : null);
                return reading;
            }
        }

        ClearLight();
        foreach (var path in paths)
        {
            if (path.Length == 0 || path.StartsWith(UsbInterface, StringComparison.OrdinalIgnoreCase))
                continue;

            bool bluetooth;
            var battery = ReadBluetoothBattery(path, out bluetooth);
            found |= bluetooth;
            if (battery.HasValue)
            {
                var reading = DecodeBattery(battery.Value);
                return new BatteryReading(reading.Text + " · Bluetooth", reading.Level, reading.Charging);
            }
        }

        return new BatteryReading(found ? "Leitura da bateria indisponível" : "Conecte via USB ou Bluetooth");
    }

    public void ClearLight()
    {
        UpdateLight(null);
    }

    private void UpdateLight(string chargingPath)
    {
        if (SamePath(litPath, chargingPath))
            return;

        // Write only on a state change so games can still control their own lighting.
        if (litPath != null)
        {
            if (!SetLightbar(litPath, false))
                return;
            litPath = null;
        }
        if (chargingPath != null && SetLightbar(chargingPath, true))
            litPath = chargingPath;
    }

    private static bool SamePath(string first, string second)
    {
        return string.Equals(first, second, StringComparison.OrdinalIgnoreCase);
    }

    private static BatteryReading DecodeBattery(byte battery)
    {
        int state = battery >> 4;
        int level = battery & 15;
        if (state == 2)
            return new BatteryReading("100% · carga completa", 10);
        if (state == 10)
            return new BatteryReading("Carga pausada pelo controle");
        if (state == 15)
            return new BatteryReading("Erro de carga informado pelo controle");
        if (state > 1 || level > 10)
            return new BatteryReading("Estado da bateria indisponível");

        string range = level == 10 ? "100%" : string.Format("{0}–{1}%", level * 10, (level + 1) * 10);
        return new BatteryReading(range + (state == 1 ? " · carregando" : " · sem carregar"), level, state == 1);
    }

    private static byte? ReadUsbBattery(string path)
    {
        using (var device = CreateFileW(path, GenericRead, ShareReadWrite, IntPtr.Zero, OpenExisting,
                                         FileFlagOverlapped, IntPtr.Zero))
        {
            if (device.IsInvalid)
                return null;

            var report = new byte[UsbInputReportLength];
            return ReadInputReport(device, report) == UsbInputReportLength && report[0] == DefaultInputReportId
                ? (byte?)report[UsbBatteryOffset]
                : null;
        }
    }

    private static byte? ReadBluetoothBattery(string path, out bool found)
    {
        HidCapabilities capabilities;
        found = TryGetBluetoothCapabilities(path, out capabilities);
        if (!found)
            return null;

        using (var device = CreateFileW(path, GenericRead, ShareReadWrite, IntPtr.Zero, OpenExisting,
                                         FileFlagOverlapped, IntPtr.Zero))
        {
            if (device.IsInvalid)
                return null;

            var report = new byte[capabilities.InputLength];
            uint? received = ReadInputReport(device, report);
            if (received.GetValueOrDefault() > 0 && report[0] == DefaultInputReportId &&
                capabilities.FeatureLength >= FirmwareFeatureReportLength)
            {
                // A firmware query enables extended Bluetooth reports, which carry the battery byte.
                var feature = new byte[capabilities.FeatureLength];
                feature[0] = FirmwareFeatureReportId;
                if (HidD_GetFeature(device, feature, (uint)feature.Length) == 0)
                    return null;

                HidD_FlushQueue(device);
                received = ReadInputReport(device, report);
            }

            return DecodeBluetoothReport(report, received.GetValueOrDefault());
        }
    }

    private static bool TryGetBluetoothCapabilities(string path, out HidCapabilities capabilities)
    {
        capabilities = new HidCapabilities();
        // Zero desired access lets us inspect HID metadata without opening other devices for input.
        using (var device = CreateFileW(path, 0, ShareReadWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero))
        {
            if (device.IsInvalid)
                return false;

            var attributes = new HidAttributes { Size = (uint)Marshal.SizeOf(typeof(HidAttributes)) };
            if (HidD_GetAttributes(device, ref attributes) == 0 || attributes.VendorId != 0x054C ||
                attributes.ProductId != 0x0CE6)
                return false;

            SafePreparsedData data;
            byte hasData = HidD_GetPreparsedData(device, out data);
            using (data)
            {
                // This model exposes its gamepad collection as Generic Desktop / Game Pad.
                return hasData != 0 && HidP_GetCaps(data, out capabilities) == HidStatusSuccess &&
                    capabilities.UsagePage == 1 && capabilities.Usage == 5 &&
                    capabilities.InputLength >= BluetoothInputReportLength;
            }
        }
    }

    private static byte? DecodeBluetoothReport(byte[] report, uint received)
    {
        if (received < BluetoothInputReportLength || received > report.Length ||
            report[0] != BluetoothInputReportId)
            return null;

        // The report ends with the little-endian CRC-32 of the HID input header and payload.
        int crcOffset = BluetoothInputReportLength - 4;
        uint crc = UpdateCrc32(uint.MaxValue, BluetoothInputCrcSeed);
        for (int i = 0; i < crcOffset; i++)
            crc = UpdateCrc32(crc, report[i]);
        crc = ~crc;
        for (int i = 0; i < 4; i++)
        {
            if (report[crcOffset + i] != (byte)(crc >> (8 * i)))
                return null;
        }
        return report[BluetoothBatteryOffset];
    }

    private static uint UpdateCrc32(uint crc, byte value)
    {
        crc ^= value;
        for (int bit = 0; bit < 8; bit++)
            crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0 : 0xEDB88320u);
        return crc;
    }

    private static unsafe uint? ReadInputReport(SafeFileHandle device, byte[] report)
    {
        var request = new NativeOverlapped();
        fixed (byte* buffer = report)
        {
            if (ReadFile(device, buffer, (uint)report.Length, IntPtr.Zero, &request) == 0 &&
                Marshal.GetLastWin32Error() != ErrorIoPending)
                return null;

            return TransferCompleted(device, &request);
        }
    }

    private static unsafe bool SetLightbar(string path, bool orange)
    {
        using (var device = CreateFileW(path, GenericWrite, ShareReadWrite, IntPtr.Zero, OpenExisting,
                                         FileFlagOverlapped, IntPtr.Zero))
        {
            if (device.IsInvalid)
                return false;

            // The lightbar flag limits the effect to the RGB bar around the touchpad.
            var report = new byte[UsbOutputReportLength];
            report[0] = UsbOutputReportId;
            report[LightbarFlagsOffset] = LightbarControl;
            if (orange)
            {
                report[LightbarRedOffset] = 255;
                report[LightbarGreenOffset] = 72;
            }

            var request = new NativeOverlapped();
            fixed (byte* buffer = report)
            {
                if (WriteFile(device, buffer, UsbOutputReportLength, IntPtr.Zero, &request) == 0 &&
                    Marshal.GetLastWin32Error() != ErrorIoPending)
                    return false;

                return TransferCompleted(device, &request) == UsbOutputReportLength;
            }
        }
    }

    private static unsafe uint? TransferCompleted(SafeFileHandle device, NativeOverlapped* request)
    {
        uint transferred;
        if (GetOverlappedResultEx(device, request, out transferred, 1000, 0) != 0)
            return transferred;

        if (Marshal.GetLastWin32Error() == WaitTimeout)
        {
            CancelIoEx(device, request);
            // Keep the buffer and OVERLAPPED alive until cancellation completes.
            GetOverlappedResult(device, request, out transferred, 1);
        }
        return null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HidAttributes
    {
        public uint Size;
        public ushort VendorId;
        public ushort ProductId;
        public ushort Version;
    }

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct HidCapabilities
    {
        public ushort Usage;
        public ushort UsagePage;
        public ushort InputLength;
        public ushort OutputLength;
        public ushort FeatureLength;
        private fixed ushort ReservedAndCounts[27];
    }

    private sealed class SafePreparsedData : SafeHandleZeroOrMinusOneIsInvalid
    {
        private SafePreparsedData() : base(true) { }

        protected override bool ReleaseHandle()
        {
            return HidD_FreePreparsedData(handle) != 0;
        }
    }

    [DllImport("hid.dll", ExactSpelling = true)]
    private static extern byte HidD_GetAttributes(SafeFileHandle device, ref HidAttributes attributes);

    [DllImport("hid.dll", ExactSpelling = true)]
    private static extern byte HidD_GetPreparsedData(SafeFileHandle device, out SafePreparsedData data);

    [DllImport("hid.dll", ExactSpelling = true)]
    private static extern byte HidD_FreePreparsedData(IntPtr data);

    [DllImport("hid.dll", ExactSpelling = true)]
    private static extern int HidP_GetCaps(SafePreparsedData data, out HidCapabilities capabilities);

    [DllImport("hid.dll", ExactSpelling = true)]
    private static extern byte HidD_GetFeature(SafeFileHandle device, [In, Out] byte[] report, uint length);

    [DllImport("hid.dll", ExactSpelling = true)]
    private static extern byte HidD_FlushQueue(SafeFileHandle device);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint CM_Get_Device_Interface_List_SizeW(out uint length, ref Guid interfaceClass,
                                                                  string deviceId, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint CM_Get_Device_Interface_ListW(ref Guid interfaceClass, string deviceId,
                                                             [Out] char[] buffer, uint length, uint flags);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security,
                                                      uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern unsafe int ReadFile(SafeFileHandle device, byte* buffer, uint length,
                                               IntPtr received, NativeOverlapped* request);

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern unsafe int WriteFile(SafeFileHandle device, byte* buffer, uint length,
                                                IntPtr sent, NativeOverlapped* request);

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern unsafe int GetOverlappedResultEx(SafeFileHandle device, NativeOverlapped* request,
                                                            out uint received, uint milliseconds, int alertable);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern unsafe int CancelIoEx(SafeFileHandle device, NativeOverlapped* request);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern unsafe int GetOverlappedResult(SafeFileHandle device, NativeOverlapped* request,
                                                          out uint received, int wait);
}
