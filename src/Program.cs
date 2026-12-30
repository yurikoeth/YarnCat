using System;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("YarnCat")]
[assembly: AssemblyProduct("YarnCat")]
[assembly: AssemblyDescription("A desktop pet that chases your cursor")]
[assembly: AssemblyVersion("0.7.0.0")]
[assembly: AssemblyFileVersion("0.7.0.0")]

namespace YarnCat
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            bool fresh;
            using (Mutex m = new Mutex(true, "YarnCat_SingleInstance", out fresh))
            {
                if (!fresh) return;
                Native.SetProcessDPIAware();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new CatForm());
            }
        }
    }
}
