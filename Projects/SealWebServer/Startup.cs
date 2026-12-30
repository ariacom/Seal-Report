using System;
using System.Diagnostics;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Newtonsoft.Json.Serialization;
using Seal.Model;
using SealWebServer.Controllers;
using SealWebServer.Models.Configuration;

namespace SealWebServer
{
    public partial class Startup
    {
        const string CorsPolicy = "cors";
        const string McpCorsPolicy = "mcp";

        public Startup(IConfiguration configuration, IWebHostEnvironment environment)
        {
            Configuration = configuration;
            Environment = environment;

            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

            //Set repository path
            Repository.RepositoryConfigurationPath = Configuration.GetValue<string>($"{Repository.SealConfigurationSectionKeyword}:{Repository.SealConfigurationRepositoryPathKeyword}");
            DebugMode = Configuration.GetValue<bool>($"{Repository.SealConfigurationSectionKeyword}:DebugMode", false);
            SessionTimeout = Configuration.GetValue<int>($"{Repository.SealConfigurationSectionKeyword}:SessionTimeout", 60);
            PathBaseProxy = Configuration.GetValue<string>($"{Repository.SealConfigurationSectionKeyword}:PathBaseProxy", null);

            WebHelper.WriteLogEntryWeb(EventLogEntryType.Information, "Starting Web Report Server");
            Audit.LogEventAudit(AuditType.EventServer, "Starting Web Report Server");
            //Default mode with the published key values, or obsolete RSA key container mode
            var encryptionWarning = Repository.Instance.Configuration.EncryptionWarning;
            if (!string.IsNullOrEmpty(encryptionWarning)) WebHelper.WriteLogEntryWeb(EventLogEntryType.Warning, "Encryption of the secrets: " + encryptionWarning);
            Audit.LogEventAudit(AuditType.EventLoggedUsers, "0");

            if (Repository.Instance.Configuration.SchedulerMode == SchedulerMode.WebServer)
            {
                WebHelper.WriteLogEntryWeb(EventLogEntryType.Information, "Starting Scheduler from the Web Report Server");
                //Run scheduler
                Task.Run(() => StartScheduler());
            }

            //Limit memory
            var mws = Configuration.GetValue<double>($"{Repository.SealConfigurationSectionKeyword}:MaxWorkingSet", 0);
            if (mws > 0) Process.GetCurrentProcess().MaxWorkingSet = new IntPtr(Convert.ToInt64(Math.Max(1, mws) * 1024 * 1024 * 1024));
        }


        public IConfiguration Configuration { get; }
        public IWebHostEnvironment Environment { get; }

        public static int SessionTimeout = 60;
        public static bool DebugMode = false;
        public static string PathBaseProxy = null;

        // This method gets called by the runtime. Use this method to add services to the container.
        public void ConfigureServices(IServiceCollection services)
        {
            ConfigureSessionServices(services, Configuration.GetSection(Repository.SealConfigurationSectionKeyword).Get<SessionConfiguration>());
            var configureOptions = Configuration.GetSection("Authentication");
            services.Configure<Authentication>(configureOptions);
            var authentication = configureOptions.Get<Authentication>();
            if (authentication != null && authentication.Enabled)
            {
                services.AddAuthentication(options =>
                    {
                        options.DefaultScheme = "Cookies";
                        options.DefaultChallengeScheme = "oidc";
                    })
                    .AddCookie("Cookies")
                    .AddOpenIdConnect("oidc", options =>
                    {
                        options.SignInScheme = "Cookies";
                        options.Authority = authentication.Id4EndPoint;//Authorized Service Center
                        //The token holds the identity
                        options.SaveTokens = true;
                        options.RequireHttpsMetadata = false;
                        options.ClientId = authentication.ClientId;//Authorization service assignment ClientId
                        options.ClientSecret = authentication.AccessKeySecret;
                        options.ResponseType = "code";
                        options.Scope.Clear();
                        options.Scope.Add("openid");
                        options.Scope.Add("profile");
                    });
            }
            services
                .AddControllersWithViews()
                .AddNewtonsoftJson(options =>
                {
                    options.SerializerSettings.ContractResolver = new DefaultContractResolver(); //Force PascalCase
                });
            //Web sites allowed to call the Web Interface from their pages: none by default
            RequestOrigin.AllowedOrigins = RequestOrigin.Parse(Configuration.GetSection($"{Repository.SealConfigurationSectionKeyword}:AllowedOrigins").Get<string[]>(), out var invalidOrigins);
            if (invalidOrigins.Length > 0) WebHelper.WriteLogEntryWeb(EventLogEntryType.Warning, $"Invalid 'AllowedOrigins' in appsettings.json, expected the address of a web site without path (e.g. https://intranet.mycompany.com): {string.Join(", ", invalidOrigins)}");
            services.AddCors(option =>
            {
                option.AddPolicy(CorsPolicy, policy => policy
                    .WithOrigins(RequestOrigin.AllowedOrigins)
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .AllowCredentials()
                );
                //MCP and OAuth endpoints: any client, authenticated by the token of the request and never by the cookies of the browser
                option.AddPolicy(McpCorsPolicy, policy => policy
                    .AllowAnyOrigin()
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                );
            });
            ConfigureMcpServices(services);
        }

        // This method gets called by the runtime. Use this method to configure the HTTP request pipeline.
        public void Configure(IApplicationBuilder app, IWebHostEnvironment env, IHostApplicationLifetime applicationLifetime)
        {
            if (!string.IsNullOrEmpty(PathBaseProxy))
            {
                app.Use((context, next) =>
                {
                    context.Request.PathBase = new PathString(PathBaseProxy);
                    return next();
                });
                app.UseForwardedHeaders(new ForwardedHeadersOptions
                {
                    ForwardedHeaders = ForwardedHeaders.All
                });
            }

            app.UseHttpsRedirection();
            UseMcpAuthentication(app);
            app.UseStaticFiles();
            app.UseSession();
            app.UseRouting();
            app.UseCors(CorsPolicy);

            app.UseAuthentication();
            app.UseAuthorization();

            app.UseEndpoints(endpoints =>
            {
                endpoints.MapControllerRoute(
                    name: "default",
                    pattern: "{action=Main}",
                    new { controller = "Home", action = "Main" }
                    );
                endpoints.MapControllerRoute(
                    name: "agent",
                    pattern: "{action=Agent}",
                    new { controller = "Home", action = "Agent" }
                    );
                MapMcp(endpoints);
                MapMcpOAuth(endpoints);
            });
            applicationLifetime.ApplicationStopping.Register(OnShutdown);

            Console.CancelKeyPress += (sender, eventArgs) =>
            {
                applicationLifetime.StopApplication();
                // Don't terminate the process immediately, wait for the Main thread to exit gracefully.
                eventArgs.Cancel = true;
            };
        }

        private void OnShutdown()
        {
            if (Repository.Instance.Configuration.SchedulerMode == SchedulerMode.WebServer)
            {
                SealReportScheduler.Instance.Shutdown();
            }
            WebHelper.WriteLogEntryWeb(EventLogEntryType.Information, "Ending Web Report Server");
            Audit.LogEventAudit(AuditType.EventServer, "Ending Web Report Server");
            Audit.LogEventAudit(AuditType.EventLoggedUsers, "0");

        }

        private void StartScheduler()
        {
            try
            {
                SealReportScheduler.Instance.Run();
            }
            catch (Exception ex)
            {
                WebHelper.WriteLogEntryWeb(EventLogEntryType.Error, ex.Message);
            }
        }
    }
}
