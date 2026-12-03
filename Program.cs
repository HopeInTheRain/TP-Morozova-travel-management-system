using Microsoft.EntityFrameworkCore;
using TravelManagement.Data;

namespace TravelManagement
{
    public class Program
    {
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            builder.Services.AddControllersWithViews();

            builder.Services.AddEndpointsApiExplorer();
            builder.Services.AddSwaggerGen();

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
