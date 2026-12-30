
using curitibano.microservico.junina.Application;
using curitibano.microservico.junina.Infra;
using curitibano.microservico.junina.Infra.Repository;

using Microsoft.EntityFrameworkCore;
using curitibano.microservico.junina.Security;
using curitibano.microservico.junina.Security.Tenancy;
using curitibano.microservico.junina.Security.Granular;
namespace curitibano.microservico.junina
{
    public class Program
    {
        public static string ConnectionString(IConfiguration configuration) =>
            configuration.GetConnectionString("Junina") ?? "Data Source=itens.db";

        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            builder.Services.AddSecurityAudit(builder.Configuration, builder.Environment);
            builder.Services.AddApiSecurity(builder.Configuration, builder.Environment);
            builder.Services.AddTenantLab(builder.Configuration, builder.Environment);
            builder.Services.AddTenantPersistenceLab(builder.Configuration, builder.Environment);
            builder.Services.AddGranularLab(builder.Configuration, builder.Environment);
            builder.Services.AddSignalR();
            // Add services to the container.

            builder.Services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(typeof(Program).Assembly));



            builder.Services.AddDbContext<JuninaDbContext>(options =>
            options.UseSqlite(ConnectionString(builder.Configuration)));

            builder.Services.AddScoped<ItemRepository>();
            builder.Services.AddScoped<VendaRepository>();
            builder.Services.AddScoped<RegistrarVendaService>();


            builder.Services.AddControllers();
            // Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
            builder.Services.AddEndpointsApiExplorer();
            builder.Services.AddSwaggerGen();

            var app = builder.Build();

            // Configure the HTTP request pipeline.
            if (app.Environment.IsDevelopment())
            {

                app.UseSwagger();
                app.UseSwaggerUI();
            }

            if (!app.Environment.IsDevelopment()) app.UseHsts();
            app.UseHttpsRedirection();
            app.Use(async (context, next) =>
            {
                context.Response.OnStarting(() =>
                {
                    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
                    context.Response.Headers["X-Frame-Options"] = "DENY";
                    context.Response.Headers["Referrer-Policy"] = "no-referrer";
                    if (context.Request.Path.StartsWithSegments("/api"))
                        context.Response.Headers.CacheControl = "no-store";
                    return Task.CompletedTask;
                });
                await next();
            });

            app.UseSecurityAuditCorrelation();
            app.UseAuthentication();
            app.UseAuthorization();


            app.MapControllers();
            app.MapTenantLab();
            app.MapTenantPersistenceLab();
            app.MapGranularLab();

            app.Run();
        }
    }
}
