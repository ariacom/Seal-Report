//
// Copyright (c) Seal Report (sealreport@gmail.com), http://www.sealreport.org.
// Licensed under the MIT License; see the LICENSE file at https://github.com/ariacom/Seal-Report.
//
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Npgsql;
using Seal.Helpers;
using Seal.Model;
using System;
using System.IO;

namespace Test
{
    /// <summary>
    /// A query stopped by a timeout gives a message saying what to do (add criteria) instead of the generic error message
    /// </summary>
    [TestClass]
    public class TestQueryTimeout
    {
        static Report loadReport()
        {
            var repository = Repository.Create();
            return Report.LoadFromFile(Path.Combine(repository.ReportsFolder, "System", "Tests", "Reports", "TST040 Complete dashboard.srex"), repository);
        }

        [TestMethod]
        public void DetectTimeouts()
        {
            Assert.IsTrue(Helper.IsQueryTimeout(new TimeoutException("Timeout during reading attempt")));
            //Npgsql: command timeout = NpgsqlException with an inner TimeoutException
            Assert.IsTrue(Helper.IsQueryTimeout(new Exception("Exception while reading from stream", new TimeoutException())));
            //PostgreSQL statement_timeout
            Assert.IsTrue(Helper.IsQueryTimeout(new PostgresException("canceling statement due to statement timeout", "ERROR", "ERROR", "57014")));
            Assert.IsFalse(Helper.IsQueryTimeout(new PostgresException("relation \"x\" does not exist", "ERROR", "ERROR", "42P01")));
            Assert.IsFalse(Helper.IsQueryTimeout(new Exception("Unexpected error")));
            Assert.IsFalse(Helper.IsQueryTimeout(null));
        }

        [TestMethod]
        public void WebMessages()
        {
            var report = loadReport();
            report.WebUrl = "https://server/donnees/";
            report.ExecutionErrors = "12:40:20 Error in model 'model': The query took too long... SELECT secret FROM t ... 57014: canceling statement due to statement timeout";

            //user without the error detail: the generic message, or the timeout message
            Assert.AreEqual(report.Translate("This report has execution errors. Please check details in the Logs Files..."), report.WebExecutionErrors);
            report.HasQueryTimeout = true;
            Assert.AreEqual(report.Translate(Report.QueryTimeoutMessage), report.WebExecutionErrors);
            Assert.IsFalse(report.WebExecutionErrors.Contains("SELECT"));

            //user allowed to see the error detail: the whole error
            report.ForceShowErrorMessages = true;
            Assert.AreEqual(report.ExecutionErrors, report.WebExecutionErrors);
        }
    }
}
