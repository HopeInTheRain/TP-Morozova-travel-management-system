using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi.Models;
using TravelManagement.Data;
using TravelManagement.Security;

namespace TravelManagement
{
    public class Program
    {
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            builder.Services.AddControllersWithViews();

            builder.Services.AddEndpointsApiExplorer();
            builder.Services.AddSwaggerGen(options =>
            {
                options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.Http,
                    Scheme = "bearer",
                    Description = "Токен из POST /api/auth/login сервиса авторизации"
                });
                options.OperationFilter<ProtectedCatalogOperation>();
            });
            builder.Services.AddHttpClient(AuthServiceAuthentication.SchemeName, client =>
            {
                client.BaseAddress = new Uri((builder.Configuration["Services:Auth"] ?? "http://localhost:5051").TrimEnd('/') + "/");
                client.Timeout = TimeSpan.FromSeconds(5);
            }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false
            });
            builder.Services.AddAuthentication(AuthServiceAuthentication.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, AuthServiceAuthentication>(AuthServiceAuthentication.SchemeName, null);
            builder.Services.AddAuthorization();

            var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
            if (string.IsNullOrWhiteSpace(connectionString))
                throw new InvalidOperationException("Set ConnectionStrings:DefaultConnection for the catalog MySQL database.");

            var serverVersion = ServerVersion.Parse(builder.Configuration["Catalog:MySqlVersion"] ?? "8.0.0-mysql");
            builder.Services.AddDbContext<ApplicationDbContext>(options =>
                options.UseMySql(connectionString, serverVersion));

            var app = builder.Build();

            if (app.Environment.IsDevelopment())
            {
                app.UseSwagger();
                app.UseSwaggerUI();
            }

            app.UseHttpsRedirection();

            app.UseStaticFiles();

            app.UseRouting();

            app.UseAuthentication();
            app.UseAuthorization();

            app.MapControllerRoute(
                name: "default",
                pattern: "{controller=Home}/{action=Index}/{id?}");


            app.MapControllers();
            app.MapGet("/health/live", () => Results.Ok(new { service = "catalog", status = "live" }));
            app.MapGet("/health/ready", async (ApplicationDbContext db, CancellationToken cancellationToken) =>
            {
                if (await db.Database.CanConnectAsync(cancellationToken))
                    return Results.Ok(new { service = "catalog", status = "ready" });
                return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            });

            app.Run();
        }
    }
}
