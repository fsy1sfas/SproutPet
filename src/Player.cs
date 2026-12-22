using System;
using System.Reflection;
using System.Windows;

namespace SproutPet
{
    public static class Player
    {
        [STAThread]
        static int Main() {
            try {
                var pet=Package.ReadPlayer(Assembly.GetExecutingAssembly().Location);
                var app=new Application {ShutdownMode=ShutdownMode.OnMainWindowClose};
                return app.Run(new DesktopPet(pet));
            } catch(Exception e) {
                MessageBox.Show("无法打开桌宠。\n"+e.Message,"芽伴桌宠",MessageBoxButton.OK,MessageBoxImage.Warning);
                return 1;
            }
        }
    }
}
