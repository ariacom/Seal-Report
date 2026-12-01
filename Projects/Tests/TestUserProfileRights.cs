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
    /// Right to edit the profile (SecurityGroup.EditProfile of the default group): without it, the options of the profile are those of the group,
    /// the profile is still saved (recent reports, favorites, AI panel...)
    /// </summary>
    [TestClass]
    public class TestUserProfileRights
    {
        SecurityUser newUser(bool editProfile, bool editConnections = true)
        {
            var repository = Repository.Create();
            var security = new SealSecurity() { Repository = repository, UseCustomScript = true };
            security.Groups.Add(new SecurityGroup() { Name = "Abonnés", Weight = 1, EditProfile = editProfile, EditConnections = editConnections, Culture = "French" });
            //Group of lower weight that keeps the default EditProfile = true: the right is the one of the default group
            security.Groups.Add(new SecurityGroup() { Name = "Palier", Weight = 0 });
            security.Script = @"@{
    Seal.Model.SecurityUser user = Model;
    user.AddSecurityGroup(""Abonnés"");
    user.AddSecurityGroup(""Palier"");
}";
            var user = new SecurityUser(security) { WebUserName = "test_profile_rights_" + Path.GetRandomFileName() };
            user.Authenticate();
            Assert.IsTrue(user.IsAuthenticated);
            Assert.AreEqual("Abonnés", user.DefaultGroup.Name);
            return user;
        }

        void saveOptions(SecurityUser user)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(user.ProfilePath));
            var profile = new SecurityUserProfile() { Path = user.ProfilePath, Culture = "German", OnStartup = StartupOptions.ExecuteReport, StartUpReport = @"\Test.srex", StartupReportName = "Test", ExecutionMode = ExecutionMode.NewWindow, LastFolder = @"\Catalogue" };
            profile.Connections.Add(new DefaultConnection() { SourceGUID = "s", ConnectionGUID = "c" });
            profile.SaveToFile();
        }

        void cleanup(SecurityUser user)
        {
            var folder = Path.GetDirectoryName(user.ProfilePath);
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }

        [TestMethod]
        public void OptionsIgnoredWithoutTheRight()
        {
            var user = newUser(false);
            try
            {
                Assert.IsFalse(user.EditProfile);
                Assert.IsFalse(user.EditConnections);
                saveOptions(user);
                user.LoadProfile();
                Assert.AreEqual("", user.Profile.Culture);
                Assert.AreEqual(StartupOptions.Default, user.Profile.OnStartup);
                Assert.AreEqual("", user.Profile.StartUpReport);
                Assert.AreEqual(ExecutionMode.Default, user.Profile.ExecutionMode);
                Assert.AreEqual(0, user.Profile.Connections.Count);
                //The rest of the profile is kept and saved
                Assert.AreEqual(@"\Catalogue", user.Profile.LastFolder);
                user.Profile.LastFolder = @"\Logement";
                Assert.IsTrue(user.SaveProfile());
                user.LoadProfile();
                Assert.AreEqual(@"\Logement", user.Profile.LastFolder);
            }
            finally
            {
                cleanup(user);
            }
        }

        [TestMethod]
        public void ConnectionsIgnoredWithoutTheirRight()
        {
            var user = newUser(true, false);
            try
            {
                Assert.IsTrue(user.EditProfile);
                Assert.IsFalse(user.EditConnections);
                saveOptions(user);
                user.LoadProfile();
                //The other options are kept
                Assert.AreEqual("German", user.Profile.Culture);
                Assert.AreEqual(StartupOptions.ExecuteReport, user.Profile.OnStartup);
                Assert.AreEqual(0, user.Profile.Connections.Count);
            }
            finally
            {
                cleanup(user);
            }
        }

        [TestMethod]
        public void OptionsKeptWithTheRight()
        {
            var user = newUser(true);
            try
            {
                Assert.IsTrue(user.EditProfile);
                Assert.IsTrue(user.EditConnections);
                saveOptions(user);
                user.LoadProfile();
                Assert.AreEqual("German", user.Profile.Culture);
                Assert.AreEqual(StartupOptions.ExecuteReport, user.Profile.OnStartup);
                Assert.AreEqual(ExecutionMode.NewWindow, user.Profile.ExecutionMode);
                Assert.AreEqual(1, user.Profile.Connections.Count);
            }
            finally
            {
                cleanup(user);
            }
        }
    }
}
