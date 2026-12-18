//
// Copyright (c) Seal Report (sealreport@gmail.com), http://www.sealreport.org.
// Licensed under the MIT License; see the LICENSE file at https://github.com/ariacom/Seal-Report.
//
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Seal.Model;
using System.IO;

namespace Test
{
    /// <summary>
    /// Lightweight read of the report files for the web listing (Report.GetListingInfo)
    /// </summary>
    [TestClass]
    public class TestReportListing
    {
        static string samplePath(string name)
        {
            return Path.Combine(Repository.Instance.ReportsFolder, "Samples", name);
        }

        [TestMethod]
        public void SingleViewWithoutOutput()
        {
            var info = Report.GetListingInfo(samplePath("01-Simple list (Products).srex"));
            Assert.AreEqual(0, info.OtherWebViews);
            Assert.AreEqual(0, info.Outputs.Count);
            Assert.IsFalse(info.HasViewOrOutputChoice(true, "someone"), "only the main view: no button 'Views and outputs'");
        }

        [TestMethod]
        public void ViewsAndOutputs()
        {
            var info = Report.GetListingInfo(samplePath("07-Outputs and schedules.srex"));
            Assert.AreEqual(1, info.OtherWebViews);
            Assert.AreEqual(5, info.Outputs.Count);
            Assert.IsTrue(info.HasSchedule);
            Assert.IsTrue(info.HasViewOrOutputChoice(false, "someone"), "another view, even without the right to execute the outputs");
        }

        [TestMethod]
        public void OutputsOnlyWithTheRight()
        {
            var info = new ReportListingInfo();
            info.Outputs.Add((true, ""));
            Assert.IsTrue(info.HasViewOrOutputChoice(true, "someone"));
            Assert.IsFalse(info.HasViewOrOutputChoice(false, "someone"), "no right 'Execute reports and outputs'");

            //A private output is proposed to its owner only
            info.Outputs[0] = (false, "owner");
            Assert.IsFalse(info.HasViewOrOutputChoice(true, "someone"));
            Assert.IsTrue(info.HasViewOrOutputChoice(true, "owner"));
        }

        [TestMethod]
        public void UnreadableFile()
        {
            var info = Report.GetListingInfo(samplePath("does not exist.srex"));
            Assert.IsFalse(info.IsTask);
            Assert.IsFalse(info.HasViewOrOutputChoice(true, "someone"));
        }
    }
}
