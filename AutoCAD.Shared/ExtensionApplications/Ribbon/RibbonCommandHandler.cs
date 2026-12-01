using System;
using System.Windows.Input;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.Windows;

namespace AutoCAD.Shared.Utils
{
    public class RibbonCommandHandler : ICommand
    {
        public bool CanExecute(object? parameter) => true;

        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public void Execute(object? parameter)
        {
            if (parameter is RibbonButton button)
            {
                string? cmd = button.CommandParameter as string;
                if (!string.IsNullOrEmpty(cmd))
                {
                    var doc = Application.DocumentManager.MdiActiveDocument;
                    if (doc != null)
                    {
                        doc.SendStringToExecute("\x03\x03" + cmd + " ", true, false, false);
                    }
                }
            }
        }
    }
}
