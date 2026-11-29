using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TrabajoSocial.Domain.Entities.Catalogs;
using TrabajoSocial.Domain.Entities.Reports;
using TrabajoSocial.Domain.Entities.Settings;
using TrabajoSocial.Domain.Entities.SocialWorkers;
using static TrabajoSocial.Infrastructure.Persistence.Configurations.EntityTypeBuilderExtensions;

namespace TrabajoSocial.Infrastructure.Persistence.Configurations;

internal sealed class SocialWorkerConfiguration : IEntityTypeConfiguration<SocialWorker>
{
    public void Configure(EntityTypeBuilder<SocialWorker> builder)
    {
        builder.ToTable("SocialWorkers", Schemas.Default);
        builder.ConfigureBase();

        builder.Property(e => e.FirstNames).HasMaxLength(100).IsRequired();
        builder.Property(e => e.LastNames).HasMaxLength(100).IsRequired();
        builder.Property(e => e.IdentityCard).HasMaxLength(15).IsRequired();
        builder.Property(e => e.AntsRegistrationNumber).HasMaxLength(30).IsRequired();
        builder.Property(e => e.SocialWorkersAssociation).HasMaxLength(200).IsRequired();

        builder.HasIndex(e => e.IdentityCard).IsUnique().HasFilter(NotDeleted);
        builder.HasIndex(e => e.AntsRegistrationNumber).IsUnique().HasFilter(NotDeleted);
        builder.HasIndex(e => e.UserId).IsUnique().HasFilter(NotNullAndNotDeleted(nameof(SocialWorker.UserId)));

        builder.HasOne(e => e.User).WithOne(u => u.SocialWorker).HasForeignKey<SocialWorker>(e => e.UserId);
        builder.HasOne(e => e.Status).WithMany().HasForeignKey(e => e.StatusId);
    }
}

internal sealed class CompanySettingConfiguration : IEntityTypeConfiguration<CompanySetting>
{
    public void Configure(EntityTypeBuilder<CompanySetting> builder)
    {
        builder.ToTable("CompanySettings", Schemas.Default);
        builder.ConfigureBase();

        builder.Property(e => e.CompanyName).HasMaxLength(150).IsRequired();
        builder.Property(e => e.ReportInstitutionName).HasMaxLength(150);
        builder.Property(e => e.LogoPath).HasMaxLength(300);
        builder.Property(e => e.ReportHeaderPath).HasMaxLength(300);
    }
}

internal sealed class SocialReportConfiguration : IEntityTypeConfiguration<SocialReport>
{
    public void Configure(EntityTypeBuilder<SocialReport> builder)
    {
        builder.ToTable("SocialReports", Schemas.Default);
        builder.ConfigureBase();

        builder.Property(e => e.MedicalRecordNumber).HasMaxLength(SocialReportLimits.MedicalRecordNumber).IsRequired();
        builder.Property(e => e.LastNames).HasMaxLength(SocialReportLimits.Names).IsRequired();
        builder.Property(e => e.FirstNames).HasMaxLength(SocialReportLimits.Names).IsRequired();
        builder.Property(e => e.IdentityCard).HasMaxLength(SocialReportLimits.IdentityCard);
        builder.Property(e => e.PassportNumber).HasMaxLength(SocialReportLimits.PassportNumber);
        builder.Property(e => e.BirthPlace).HasMaxLength(SocialReportLimits.BirthPlace);
        builder.Property(e => e.HomeAddress).HasMaxLength(SocialReportLimits.Address);
        builder.Property(e => e.Locality).HasMaxLength(SocialReportLimits.Locality);
        builder.Property(e => e.OtherSocialSecurity).HasMaxLength(SocialReportLimits.SocialSecurity);
        builder.Property(e => e.Workplace).HasMaxLength(SocialReportLimits.FullLine);
        builder.Property(e => e.WorkAddress).HasMaxLength(SocialReportLimits.Address);
        builder.Property(e => e.WorkSchedule).HasMaxLength(SocialReportLimits.WorkSchedule);
        builder.Property(e => e.ContactAddress).HasMaxLength(SocialReportLimits.Address);
        builder.Property(e => e.MedicalSocialArea).HasMaxLength(SocialReportLimits.MedicalSocialArea);
        builder.Property(e => e.PsychosocialArea).HasMaxLength(SocialReportLimits.PsychosocialArea);
        builder.Property(e => e.SocioeconomicArea).HasMaxLength(SocialReportLimits.SocioeconomicArea);
        builder.Property(e => e.PhysicalEnvironmentArea).HasMaxLength(SocialReportLimits.PhysicalEnvironmentArea);
        builder.Property(e => e.ReferralServices).HasMaxLength(SocialReportLimits.ReferralServices);
        builder.Property(e => e.Observations).HasMaxLength(SocialReportLimits.Observations);
        // Se guarda como número (1 = P, 2 = PE, 3 = NA).
        builder.Property(e => e.ConditionType);

        builder.HasIndex(e => new { e.SocialWorkerId, e.AdmissionDate });
        // Reporte de admisiones por día (administrador: todos los informes).
        builder.HasIndex(e => e.AdmissionDate);
        builder.HasIndex(e => e.CreatedBy);
        builder.HasIndex(e => e.MedicalRecordNumber);
        builder.HasIndex(e => e.IdentityCard);

        builder.HasOne(e => e.SocialWorker).WithMany().HasForeignKey(e => e.SocialWorkerId).IsRequired(false);
        builder.HasOne(e => e.Religion).WithMany().HasForeignKey(e => e.ReligionId);
        builder.HasOne(e => e.BirthCountry).WithMany().HasForeignKey(e => e.BirthCountryId);
        builder.HasOne(e => e.BirthState).WithMany().HasForeignKey(e => e.BirthStateId);
        builder.HasOne(e => e.Gender).WithMany().HasForeignKey(e => e.GenderId);
        builder.HasOne(e => e.MaritalStatus).WithMany().HasForeignKey(e => e.MaritalStatusId);
        builder.HasOne(e => e.EducationLevel).WithMany().HasForeignKey(e => e.EducationLevelId);
        builder.HasOne(e => e.Profession).WithMany().HasForeignKey(e => e.ProfessionId);
        builder.HasOne(e => e.Occupation).WithMany().HasForeignKey(e => e.OccupationId);

        // Columnas de la primera versión, reemplazadas por SocialReportPhones. Se conservan (sin uso,
        // como propiedades "sombra") porque no se eliminan columnas con datos sin que el usuario lo
        // decida; la migración ReportPhones copió su contenido a la tabla nueva.
        builder.Property<string?>("Phone1").HasMaxLength(12);
        builder.Property<string?>("Phone2").HasMaxLength(12);
        builder.Property<string?>("WorkPhone").HasMaxLength(12);
        builder.Property<string?>("ContactPhone").HasMaxLength(12);
        builder.Property<Guid?>("ContactKinshipId");
        builder.HasOne<Kinship>().WithMany().HasForeignKey("ContactKinshipId");

        // Campos que salieron del formulario y del PDF: municipio, raza, IPASME, póliza, referido
        // por, paciente de pediatría (y su representante) y diagnóstico clínico. Igual que arriba,
        // las columnas se conservan con los datos que ya tenían; el sistema ya no las lee ni las escribe.
        builder.Property<Guid?>("BirthMunicipalityId");
        builder.HasOne<Municipality>().WithMany().HasForeignKey("BirthMunicipalityId");
        builder.Property<Guid?>("RaceId");
        builder.HasOne<Race>().WithMany().HasForeignKey("RaceId");
        builder.Property<bool?>("HasIpasme");
        builder.Property<string?>("InsurancePolicy").HasMaxLength(30);
        builder.Property<string?>("ReferredBy").HasMaxLength(100);
        builder.Property<bool>("IsPediatric");
        builder.Property<string?>("GuardianFullName").HasMaxLength(50);
        builder.Property<string?>("GuardianIdentityCard").HasMaxLength(15);
        builder.Property<Guid?>("GuardianKinshipId");
        builder.HasOne<Kinship>().WithMany().HasForeignKey("GuardianKinshipId");
        builder.Property<string?>("ClinicalDiagnosis").HasMaxLength(250);

        // Un solo familiar por informe en la versión anterior; la migración ReportContacts lo copió a
        // SocialReportContacts (familiar 1). La columna se conserva con su dato, sin uso.
        builder.Property<string?>("ContactFullName").HasMaxLength(100);
    }
}

internal sealed class SocialReportContactConfiguration : IEntityTypeConfiguration<SocialReportContact>
{
    public void Configure(EntityTypeBuilder<SocialReportContact> builder)
    {
        builder.ToTable("SocialReportContacts", Schemas.Default);
        builder.ConfigureBase();

        builder.Property(e => e.FullName).HasMaxLength(SocialReportLimits.FullLine);
        builder.HasIndex(e => new { e.SocialReportId, e.SortOrder });

        builder.HasOne(e => e.SocialReport).WithMany(r => r.Contacts).HasForeignKey(e => e.SocialReportId);
        builder.HasOne(e => e.Kinship).WithMany().HasForeignKey(e => e.KinshipId);
    }
}

internal sealed class SocialReportPhoneConfiguration : IEntityTypeConfiguration<SocialReportPhone>
{
    public void Configure(EntityTypeBuilder<SocialReportPhone> builder)
    {
        builder.ToTable("SocialReportPhones", Schemas.Default);
        builder.ConfigureBase();

        builder.Property(e => e.Number).HasMaxLength(SocialReportLimits.PhoneNumber).IsRequired();
        builder.HasIndex(e => new { e.SocialReportId, e.Kind, e.SortOrder });

        builder.HasOne(e => e.SocialReport).WithMany(r => r.Phones).HasForeignKey(e => e.SocialReportId);
        builder.HasOne(e => e.AreaCode).WithMany().HasForeignKey(e => e.AreaCodeId);
        builder.HasOne(e => e.Kinship).WithMany().HasForeignKey(e => e.KinshipId);
        builder.HasOne(e => e.Contact).WithMany(c => c.Phones).HasForeignKey(e => e.ContactId);
    }
}

internal sealed class SocialReportChangeConfiguration : IEntityTypeConfiguration<SocialReportChange>
{
    public void Configure(EntityTypeBuilder<SocialReportChange> builder)
    {
        builder.ToTable("SocialReportChanges", Schemas.Default);
        builder.ConfigureBase();

        builder.Property(e => e.UserFullName).HasMaxLength(SocialReportChangeLimits.UserFullName).IsRequired();
        builder.Property(e => e.ChangedFields).HasMaxLength(SocialReportChangeLimits.ChangedFields);
        builder.HasIndex(e => new { e.SocialReportId, e.CreatedAt });

        builder.HasOne(e => e.SocialReport).WithMany().HasForeignKey(e => e.SocialReportId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SeedHistoryConfiguration : IEntityTypeConfiguration<SeedHistory>
{
    public void Configure(EntityTypeBuilder<SeedHistory> builder)
    {
        builder.ToTable("SeedHistory", Schemas.Default);
        builder.ConfigureBase();

        builder.Property(e => e.Key).HasMaxLength(100).IsRequired();
        builder.HasIndex(e => e.Key).IsUnique();
    }
}
