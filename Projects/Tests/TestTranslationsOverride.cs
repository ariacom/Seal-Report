//
// Copyright (c) Seal Report (sealreport@gmail.com), http://www.sealreport.org.
// Licensed under the MIT License; see the LICENSE file at https://github.com/ariacom/Seal-Report.
//
using ClosedXML.Excel;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Seal.Model;
using System;
using System.IO;

namespace Test
{
    /// <summary>
    /// Translations*.xlsx other than Translations.xlsx override the standard texts (Translations.xlsx is replaced by each installation or patch):
    /// they are loaded after it, in the order of their names, and an empty cell keeps the text loaded before
    /// </summary>
    [TestClass]
    public class TestTranslationsOverride
    {
        static void writeTranslations(string path, params string[][] rows)
        {
            using var workbook = new XLWorkbook();
            var sheet = workbook.AddWorksheet("Translations");
            for (int r = 0; r < rows.Length; r++)
                for (int c = 0; c < rows[r].Length; c++)
                    if (rows[r][c] != null) sheet.Cell(r + 1, c + 1).Value = rows[r][c];
            workbook.SaveAs(path);
        }

        [TestMethod]
        public void CustomFileOverridesTheStandard()
        {
            var folder = Path.Combine(Path.GetTempPath(), "seal_test_translations_" + Guid.NewGuid().ToString("N"));
            var settings = Path.Combine(folder, "Settings");
            Directory.CreateDirectory(settings);
            try
            {
                string[] header = { "Context", "Reference", "en", "fr" };
                writeTranslations(Path.Combine(settings, "Translations.xlsx"), header,
                    new[] { "Report", "Error text", null, "Texte d'erreur standard" },
                    new[] { "Report", "Other text", null, "Autre texte" },
                    new[] { "Web", "Kept text", "Kept", "Gardé" });
                //A single row: the file must still be read; 'Z' before 'T' in a raw listing must not matter
                writeTranslations(Path.Combine(settings, "Translations.Custom.xlsx"), header,
                    new[] { "Report", "Error text", "Custom error", "Erreur personnalisée" });
                writeTranslations(Path.Combine(settings, "Translations.Z.xlsx"), header,
                    new[] { "Web", "Kept text", null, "Gardé Z" });

                var repository = Repository.Create(folder);
                Assert.AreEqual("Erreur personnalisée", repository.Translate("fr", "Report", "Error text"));
                Assert.AreEqual("Custom error", repository.Translate("en", "Report", "Error text"));
                Assert.AreEqual("Autre texte", repository.Translate("fr", "Report", "Other text"));
                Assert.AreEqual("Gardé Z", repository.Translate("fr", "Web", "Kept text"));
                Assert.AreEqual("Kept", repository.Translate("en", "Web", "Kept text"), "An empty cell of an override file must keep the standard text");
            }
            finally
            {
                try { Directory.Delete(folder, true); } catch { }
            }
        }
    }
}
