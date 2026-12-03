using System.Diagnostics;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using AutoCAD.Shared.Utils;

namespace AutoCAD.Shared
{
    /// <summary>Chuẩn công ty dùng chung cho mọi bản vẽ.</summary>
    public class StandardCommands
    {
        /// <summary>Áp chuẩn layer (màu, kiểu nét, độ dày nét) từ layer-standard.json cho bản vẽ hiện tại; tùy chọn mở file để chỉnh.</summary>
        [CommandMethod("LAYER_STANDARD")]
        public void ApplyLayerStandard()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var editor = document.Editor;

            var options = new PromptKeywordOptions($"\nChuẩn layer: {LayerHelper.StandardFilePath}\n[ApDung/MoFile] <ApDung>: ") { AllowNone = true };
            options.Keywords.Add("ApDung");
            options.Keywords.Add("MoFile");
            options.Keywords.Default = "ApDung";
            var answer = editor.GetKeywords(options);
            if (answer.Status == PromptStatus.Cancel) return;

            if (answer.Status == PromptStatus.OK && answer.StringResult == "MoFile")
            {
                LayerHelper.LoadStandard(); // tạo file mặc định nếu chưa có
                try { Process.Start(new ProcessStartInfo("notepad.exe", $"\"{LayerHelper.StandardFilePath}\"") { UseShellExecute = true }); }
                catch (System.Exception swallowedException) { AutoCAD.Shared.Utils.ErrorLog.Write("StandardCommands", swallowedException); editor.WriteMessage($"\n[LAYER_STANDARD] Mở thủ công: {LayerHelper.StandardFilePath}"); }
                editor.WriteMessage("\n[LAYER_STANDARD] Sửa file rồi chạy lại LAYER_STANDARD → ApDung.");
                return;
            }

            using (document.LockDocument())
            using (var transaction = document.Database.TransactionManager.StartTransaction())
            {
                int updatedCount = LayerHelper.ApplyStandardToDrawing(document.Database, transaction);
                transaction.Commit();
                editor.WriteMessage($"\n[LAYER_STANDARD] Đã áp chuẩn cho {updatedCount} layer có trong bản vẽ. Layer mới tạo sau này tự theo chuẩn.");
            }
        }
    }
}
