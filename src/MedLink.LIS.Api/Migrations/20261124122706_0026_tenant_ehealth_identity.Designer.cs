using System;
using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace MedLink.LIS.Api.Migrations
{
    [DbContext(typeof(LisDbContext))]
    [Migration("20261124122706_0026_tenant_ehealth_identity")]
    partial class _0026_tenant_ehealth_identity
    {
        protected override void BuildTargetModel(ModelBuilder modelBuilder)
        {
#pragma warning disable 612, 618
            modelBuilder
                .HasAnnotation("ProductVersion", "8.0.10")
                .HasAnnotation("Relational:MaxIdentifierLength", 63);

            NpgsqlModelBuilderExtensions.UseIdentityByDefaultColumns(modelBuilder);

            modelBuilder.Entity("Core.Base.Data.SimpleDataDto", b =>
                {
                    b.Property<string>("Data")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("data");

                    b.ToTable((string)null);
                });

            modelBuilder.Entity("Core.Security.Models.ApplicationRowLevelRight", b =>
                {
                    b.Property<string>("Id")
                        .ValueGeneratedOnAdd()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Caption")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("caption");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("EntityName")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("entity_name");

                    b.Property<string>("HierarchyFieldName")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("hierarchy_field_name");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<bool>("IsHierarchical")
                        .HasColumnType("boolean")
                        .HasColumnName("is_hierarchical");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.HasKey("Id")
                        .HasName("pk_sys_application_row_level_right");

                    b.ToTable("sys_application_row_level_right");
                });

            modelBuilder.Entity("Core.Security.Models.FieldRight", b =>
                {
                    b.Property<string>("Id")
                        .ValueGeneratedOnAdd()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<int>("AccessLevel")
                        .HasColumnType("integer")
                        .HasColumnName("access_level");

                    b.Property<string>("Caption")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("caption");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("FieldName")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("field_name");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("RightId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("right_id");

                    b.HasKey("Id")
                        .HasName("pk_sys_field_right");

                    b.HasIndex("RightId")
                        .HasDatabaseName("ix_sys_field_right_right_id");

                    b.ToTable("sys_field_right");
                });

            modelBuilder.Entity("Core.Security.Models.OperationRight", b =>
                {
                    b.Property<string>("Id")
                        .ValueGeneratedOnAdd()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<int>("AccessLevel")
                        .HasColumnType("integer")
                        .HasColumnName("access_level");

                    b.Property<string>("Caption")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("caption");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("OperationName")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("operation_name");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.HasKey("Id")
                        .HasName("pk_sys_operation_right");

                    b.ToTable("sys_operation_right");
                });

            modelBuilder.Entity("Core.Security.Models.Profile", b =>
                {
                    b.Property<string>("Id")
                        .ValueGeneratedOnAdd()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Caption")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("caption");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("TypeId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("type_id");

                    b.HasKey("Id")
                        .HasName("pk_sys_profile");

                    b.ToTable("sys_profile");
                });

            modelBuilder.Entity("Core.Security.Models.ProfileOperationRight", b =>
                {
                    b.Property<string>("Id")
                        .ValueGeneratedOnAdd()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("OperationRightId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("operation_right_id");

                    b.Property<string>("ProfileId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("profile_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.HasKey("Id")
                        .HasName("pk_sys_profile_operation_right");

                    b.HasIndex("OperationRightId")
                        .HasDatabaseName("ix_sys_profile_operation_right_operation_right_id");

                    b.HasIndex("ProfileId")
                        .HasDatabaseName("ix_sys_profile_operation_right_profile_id");

                    b.ToTable("sys_profile_operation_right");
                });

            modelBuilder.Entity("Core.Security.Models.ProfileRight", b =>
                {
                    b.Property<string>("Id")
                        .ValueGeneratedOnAdd()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("ProfileId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("profile_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("RightId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("right_id");

                    b.HasKey("Id")
                        .HasName("pk_sys_profile_right");

                    b.HasIndex("ProfileId")
                        .HasDatabaseName("ix_sys_profile_right_profile_id");

                    b.HasIndex("RightId")
                        .HasDatabaseName("ix_sys_profile_right_right_id");

                    b.ToTable("sys_profile_right");
                });

            modelBuilder.Entity("Core.Security.Models.ProfileRole", b =>
                {
                    b.Property<string>("Id")
                        .ValueGeneratedOnAdd()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("ProfileId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("profile_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("RoleId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("role_id");

                    b.HasKey("Id")
                        .HasName("pk_sys_profile_role");

                    b.HasIndex("ProfileId")
                        .HasDatabaseName("ix_sys_profile_role_profile_id");

                    b.HasIndex("RoleId")
                        .HasDatabaseName("ix_sys_profile_role_role_id");

                    b.ToTable("sys_profile_role");
                });

            modelBuilder.Entity("Core.Security.Models.Right", b =>
                {
                    b.Property<string>("Id")
                        .ValueGeneratedOnAdd()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Caption")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("caption");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<int>("EntityAccessLevel")
                        .HasColumnType("integer")
                        .HasColumnName("entity_access_level");

                    b.Property<string>("EntityName")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("entity_name");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.HasKey("Id")
                        .HasName("pk_sys_right");

                    b.ToTable("sys_right");
                });

            modelBuilder.Entity("Core.Security.Models.Role", b =>
                {
                    b.Property<string>("Id")
                        .ValueGeneratedOnAdd()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Caption")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("caption");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.HasKey("Id")
                        .HasName("pk_sys_role");

                    b.ToTable("sys_role");
                });

            modelBuilder.Entity("Core.Security.Models.RoleOperationRight", b =>
                {
                    b.Property<string>("Id")
                        .ValueGeneratedOnAdd()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("OperationRightId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("operation_right_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("RoleId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("role_id");

                    b.HasKey("Id")
                        .HasName("pk_sys_role_operation_right");

                    b.HasIndex("OperationRightId")
                        .HasDatabaseName("ix_sys_role_operation_right_operation_right_id");

                    b.HasIndex("RoleId")
                        .HasDatabaseName("ix_sys_role_operation_right_role_id");

                    b.ToTable("sys_role_operation_right");
                });

            modelBuilder.Entity("Core.Security.Models.RoleRight", b =>
                {
                    b.Property<string>("Id")
                        .ValueGeneratedOnAdd()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("RightId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("right_id");

                    b.Property<string>("RoleId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("role_id");

                    b.HasKey("Id")
                        .HasName("pk_sys_role_right");

                    b.HasIndex("RightId")
                        .HasDatabaseName("ix_sys_role_right_right_id");

                    b.HasIndex("RoleId")
                        .HasDatabaseName("ix_sys_role_right_role_id");

                    b.ToTable("sys_role_right");
                });

            modelBuilder.Entity("Core.Security.Models.RowLevelRight", b =>
                {
                    b.Property<string>("Id")
                        .ValueGeneratedOnAdd()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<int>("AccessType")
                        .HasColumnType("integer")
                        .HasColumnName("access_type");

                    b.Property<string>("Caption")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("caption");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("EntityName")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("entity_name");

                    b.Property<string>("MainEntityName")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("main_entity_name");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("ProfileId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("profile_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.HasKey("Id")
                        .HasName("pk_sys_row_level_right");

                    b.HasAlternateKey("ProfileId", "EntityName", "MainEntityName")
                        .HasName("ak_sys_row_level_right_profile_id_entity_name_main_entity_name");

                    b.ToTable("sys_row_level_right");
                });

            modelBuilder.Entity("Core.Security.Models.RowLevelSecurityObject", b =>
                {
                    b.Property<string>("Id")
                        .ValueGeneratedOnAdd()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("EntityId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("entity_id");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("RowLevelRightId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("row_level_right_id");

                    b.HasKey("Id")
                        .HasName("pk_sys_row_level_security_object");

                    b.HasIndex("RowLevelRightId")
                        .HasDatabaseName("ix_sys_row_level_security_object_row_level_right_id");

                    b.ToTable("sys_row_level_security_object");
                });

            modelBuilder.Entity("Core.Security.Models.UserDefaultValue", b =>
                {
                    b.Property<string>("Id")
                        .ValueGeneratedOnAdd()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("EntityName")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("entity_name");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("UserId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("user_id");

                    b.Property<string>("ValueId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("value_id");

                    b.HasKey("Id")
                        .HasName("pk_sys_user_default_value");

                    b.HasAlternateKey("UserId", "EntityName")
                        .HasName("ak_sys_user_default_value_user_id_entity_name");

                    b.ToTable("sys_user_default_value");
                });

            modelBuilder.Entity("Core.Security.Models.UserProfile", b =>
                {
                    b.Property<string>("Id")
                        .ValueGeneratedOnAdd()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("ProfileId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("profile_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("UserId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("user_id");

                    b.HasKey("Id")
                        .HasName("pk_sys_user_profile");

                    b.HasIndex("ProfileId")
                        .HasDatabaseName("ix_sys_user_profile_profile_id");

                    b.HasIndex("UserId")
                        .HasDatabaseName("ix_sys_user_profile_user_id");

                    b.ToTable("sys_user_profile");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.CmnEnumRecord", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Caption")
                        .HasColumnType("text")
                        .HasColumnName("caption");

                    b.Property<string>("Code")
                        .HasColumnType("text")
                        .HasColumnName("code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("EnumType")
                        .HasColumnType("text")
                        .HasColumnName("enum_type");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("ParentId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("parent_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<int>("ValueType")
                        .HasColumnType("integer")
                        .HasColumnName("value_type");

                    b.HasKey("Id")
                        .HasName("pk_cmn_enum_record");

                    b.ToTable("cmn_enum_record");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.CmnPerson", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<DateTime?>("Birthday")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("birthday");

                    b.Property<string>("Caption")
                        .HasMaxLength(300)
                        .HasColumnType("character varying(300)")
                        .HasColumnName("caption");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("Description")
                        .HasMaxLength(1000)
                        .HasColumnType("character varying(1000)")
                        .HasColumnName("description");

                    b.Property<string>("Email")
                        .HasMaxLength(129)
                        .HasColumnType("character varying(129)")
                        .HasColumnName("email");

                    b.Property<string>("GenderId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("gender_id");

                    b.Property<string>("Ipn")
                        .HasMaxLength(10)
                        .HasColumnType("character varying(10)")
                        .HasColumnName("ipn");

                    b.Property<string>("LastName")
                        .HasMaxLength(100)
                        .HasColumnType("character varying(100)")
                        .HasColumnName("last_name");

                    b.Property<string>("Location")
                        .HasMaxLength(250)
                        .HasColumnType("character varying(250)")
                        .HasColumnName("location");

                    b.Property<string>("MiddleName")
                        .HasMaxLength(100)
                        .HasColumnType("character varying(100)")
                        .HasColumnName("middle_name");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .HasMaxLength(100)
                        .HasColumnType("character varying(100)")
                        .HasColumnName("name");

                    b.Property<bool>("NoIpn")
                        .HasColumnType("boolean")
                        .HasColumnName("no_ipn");

                    b.Property<string>("Phone")
                        .HasMaxLength(50)
                        .HasColumnType("character varying(50)")
                        .HasColumnName("phone");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<bool>("SubscribedToNotifications")
                        .HasColumnType("boolean")
                        .HasColumnName("subscribed_to_notifications");

                    b.Property<string>("UserId")
                        .HasColumnType("text")
                        .HasColumnName("user_id");

                    b.HasKey("Id")
                        .HasName("pk_cmn_person");

                    b.HasIndex("GenderId")
                        .HasDatabaseName("ix_cmn_person_gender_id");

                    b.HasIndex("UserId")
                        .HasDatabaseName("ix_cmn_person_user_id");

                    b.HasIndex("LastName", "Name")
                        .HasDatabaseName("ix_cmn_person_last_name_name");

                    b.ToTable("cmn_person");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.EheIncomingMedicalReferral", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Caption")
                        .HasColumnType("text")
                        .HasColumnName("caption");

                    b.Property<DateTime?>("CompleteDateInEhealth")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("complete_date_in_ehealth");

                    b.Property<string>("CompletedWithItemEntityId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("completed_with_item_entity_id");

                    b.Property<string>("CompletedWithItemEntityName")
                        .HasColumnType("text")
                        .HasColumnName("completed_with_item_entity_name");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("EhealthId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("ehealth_id");

                    b.Property<string>("EhealthPatientId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("ehealth_patient_id");

                    b.Property<string>("EhealthProgramId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("ehealth_program_id");

                    b.Property<string>("EhealthStatus")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("ehealth_status");

                    b.Property<DateTime?>("ExpirationDate")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("expiration_date");

                    b.Property<DateTime?>("LastSyncedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("last_synced_at");

                    b.Property<string>("MedicalReferralCategoryId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("medical_referral_category_id");

                    b.Property<string>("MedicalServiceProgramId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("medical_service_program_id");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("PatientCardId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("patient_card_id");

                    b.Property<string>("PatientInstruction")
                        .HasMaxLength(2000)
                        .HasColumnType("character varying(2000)")
                        .HasColumnName("patient_instruction");

                    b.Property<string>("PatientShortName")
                        .HasColumnType("text")
                        .HasColumnName("patient_short_name");

                    b.Property<string>("PriorityId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("priority_id");

                    b.Property<string>("ProcessingStatusInEhealthId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("processing_status_in_ehealth_id");

                    b.Property<decimal?>("QuantityIssued")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("quantity_issued");

                    b.Property<decimal?>("QuantityRemaining")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("quantity_remaining");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("RefNumber")
                        .HasColumnType("text")
                        .HasColumnName("ref_number");

                    b.Property<DateTime>("RegDate")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("reg_date");

                    b.Property<string>("RequesterId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("requester_id");

                    b.Property<string>("ServiceCatalogServiceId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("service_catalog_service_id");

                    b.Property<string>("StatusId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("status_id");

                    b.Property<DateTime?>("TakeInWorkDate")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("take_in_work_date");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<bool>("UsedInEhealth")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(false)
                        .HasColumnName("used_in_ehealth");

                    b.HasKey("Id")
                        .HasName("pk_ehe_incoming_medical_referral");

                    b.HasIndex("PatientCardId")
                        .HasDatabaseName("ix_ehe_incoming_medical_referral_patient_card_id");

                    b.HasIndex("ProcessingStatusInEhealthId")
                        .HasDatabaseName("ix_ehe_incoming_medical_referral_processing_status_in_ehealth_id");

                    b.HasIndex("ServiceCatalogServiceId")
                        .HasDatabaseName("ix_ehe_incoming_medical_referral_service_catalog_service_id");

                    b.HasIndex("StatusId")
                        .HasDatabaseName("ix_ehe_incoming_medical_referral_status_id");

                    b.HasIndex("TenantId", "RefNumber")
                        .HasDatabaseName("ix_ehe_incoming_medical_referral_tenant_id_ref_number");

                    b.ToTable("ehe_incoming_medical_referral");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.EheMedicalReferralCategory", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Code")
                        .HasColumnType("text")
                        .HasColumnName("code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("EhealthCode")
                        .HasColumnType("text")
                        .HasColumnName("ehealth_code");

                    b.Property<bool>("IsUsedInEhealth")
                        .HasColumnType("boolean")
                        .HasColumnName("is_used_in_ehealth");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .HasColumnType("text")
                        .HasColumnName("name");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_ehe_medical_referral_category");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_ehe_medical_referral_category_tenant_id");

                    b.ToTable("ehe_medical_referral_category");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.EheOutbox", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<int>("Attempts")
                        .HasColumnType("integer")
                        .HasColumnName("attempts");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<DateTime?>("DoneAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("done_at");

                    b.Property<string>("EntityId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("entity_id");

                    b.Property<string>("ErrorCode")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("error_code");

                    b.Property<string>("IdempotencyKey")
                        .IsRequired()
                        .HasMaxLength(200)
                        .HasColumnType("character varying(200)")
                        .HasColumnName("idempotency_key");

                    b.Property<string>("JobId")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("job_id");

                    b.Property<string>("Kind")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("kind");

                    b.Property<string>("LastError")
                        .HasMaxLength(1024)
                        .HasColumnType("character varying(1024)")
                        .HasColumnName("last_error");

                    b.Property<string>("LockedBy")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("locked_by");

                    b.Property<DateTime?>("LockedUntil")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("locked_until");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<DateTime?>("NextAttemptAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("next_attempt_at");

                    b.Property<string>("OrderId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_id");

                    b.Property<string>("Payload")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("payload");

                    b.Property<int>("PollAttempts")
                        .HasColumnType("integer")
                        .HasColumnName("poll_attempts");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("status");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<DateTime>("UpdatedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("updated_at");

                    b.HasKey("Id")
                        .HasName("pk_ehe_outbox");

                    b.HasIndex("TenantId", "IdempotencyKey")
                        .IsUnique()
                        .HasDatabaseName("ix_ehe_outbox_tenant_id_idempotency_key");

                    b.HasIndex("TenantId", "OrderId")
                        .HasDatabaseName("ix_ehe_outbox_tenant_id_order_id");

                    b.HasIndex("TenantId", "Status", "NextAttemptAt")
                        .HasDatabaseName("ix_ehe_outbox_tenant_id_status_next_attempt_at");

                    b.ToTable("ehe_outbox");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.EhePaperMedicalReferral", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Caption")
                        .HasColumnType("text")
                        .HasColumnName("caption");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("Description")
                        .HasMaxLength(3000)
                        .HasColumnType("character varying(3000)")
                        .HasColumnName("description");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("PatientCardId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("patient_card_id");

                    b.Property<DateTime?>("ProcessedDate")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("processed_date");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("RefNumber")
                        .HasColumnType("text")
                        .HasColumnName("ref_number");

                    b.Property<DateTime>("RegDate")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("reg_date");

                    b.Property<string>("RequesterEmployeeName")
                        .HasColumnType("text")
                        .HasColumnName("requester_employee_name");

                    b.Property<string>("RequesterLegalEntityEdrpou")
                        .HasMaxLength(50)
                        .HasColumnType("character varying(50)")
                        .HasColumnName("requester_legal_entity_edrpou");

                    b.Property<string>("RequesterLegalEntityName")
                        .HasColumnType("text")
                        .HasColumnName("requester_legal_entity_name");

                    b.Property<int>("Status")
                        .HasColumnType("integer")
                        .HasColumnName("status");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_ehe_paper_medical_referral");

                    b.HasIndex("PatientCardId")
                        .HasDatabaseName("ix_ehe_paper_medical_referral_patient_card_id");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_ehe_paper_medical_referral_tenant_id");

                    b.ToTable("ehe_paper_medical_referral");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.EheServiceCatalogService", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Caption")
                        .HasColumnType("text")
                        .HasColumnName("caption");

                    b.Property<string>("Code")
                        .HasColumnType("text")
                        .HasColumnName("code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("EhealthId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("ehealth_id");

                    b.Property<DateTime>("InsertedAtInEhealth")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("inserted_at_in_ehealth");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<bool>("IsComposition")
                        .HasColumnType("boolean")
                        .HasColumnName("is_composition");

                    b.Property<string>("MedicalReferralCategoryId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("medical_referral_category_id");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .HasColumnType("text")
                        .HasColumnName("name");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<bool>("RequestAllowed")
                        .HasColumnType("boolean")
                        .HasColumnName("request_allowed");

                    b.HasKey("Id")
                        .HasName("pk_ehe_service_catalog_service");

                    b.ToTable("ehe_service_catalog_service");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.IdMembership", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<DateTime>("CreatedAt")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("created_at");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<Guid>("RoleId")
                        .HasColumnType("uuid")
                        .HasColumnName("role_id");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("UserId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("user_id");

                    b.HasKey("Id")
                        .HasName("pk_id_membership");

                    b.HasIndex("TenantId", "UserId")
                        .IsUnique()
                        .HasDatabaseName("ix_id_membership_tenant_id_user_id");

                    b.ToTable("id_membership");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.IdMembershipDivision", b =>
                {
                    b.Property<Guid>("MembershipId")
                        .HasColumnType("uuid")
                        .HasColumnName("membership_id");

                    b.Property<Guid>("DivisionId")
                        .HasColumnType("uuid")
                        .HasColumnName("division_id");

                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("MembershipId", "DivisionId")
                        .HasName("pk_id_membership_division");

                    b.HasIndex("DivisionId")
                        .HasDatabaseName("ix_id_membership_division_division_id");

                    b.HasIndex("TenantId", "MembershipId", "DivisionId")
                        .IsUnique()
                        .HasDatabaseName("ix_id_membership_division_tenant_id_membership_id_division_id");

                    b.ToTable("id_membership_division");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.IdMembershipRole", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<Guid>("MembershipId")
                        .HasColumnType("uuid")
                        .HasColumnName("membership_id");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("RoleId")
                        .HasColumnType("uuid")
                        .HasColumnName("role_id");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_id_membership_role");

                    b.HasIndex("MembershipId")
                        .HasDatabaseName("ix_id_membership_role_membership_id");

                    b.HasIndex("RoleId")
                        .HasDatabaseName("ix_id_membership_role_role_id");

                    b.HasIndex("TenantId", "MembershipId", "RoleId")
                        .IsUnique()
                        .HasDatabaseName("ix_id_membership_role_tenant_id_membership_id_role_id");

                    b.ToTable("id_membership_role");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.IdPermission", b =>
                {
                    b.Property<string>("Code")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("code");

                    b.Property<string>("Caption")
                        .IsRequired()
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("caption");

                    b.HasKey("Code")
                        .HasName("pk_id_permission");

                    b.ToTable("id_permission");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.IdRole", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("IsSystem")
                        .HasColumnType("boolean")
                        .HasColumnName("is_system");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("name");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_id_role");

                    b.HasIndex("TenantId", "Code")
                        .IsUnique()
                        .HasDatabaseName("ix_id_role_tenant_id_code");

                    b.ToTable("id_role");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.IdRolePermission", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("PermissionCode")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("permission_code");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("RoleId")
                        .HasColumnType("uuid")
                        .HasColumnName("role_id");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_id_role_permission");

                    b.HasIndex("PermissionCode")
                        .HasDatabaseName("ix_id_role_permission_permission_code");

                    b.HasIndex("RoleId")
                        .HasDatabaseName("ix_id_role_permission_role_id");

                    b.HasIndex("TenantId", "RoleId", "PermissionCode")
                        .IsUnique()
                        .HasDatabaseName("ix_id_role_permission_tenant_id_role_id_permission_code");

                    b.ToTable("id_role_permission");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.IdUser", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<Guid?>("DefaultTenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("default_tenant_id");

                    b.Property<string>("DisplayName")
                        .HasMaxLength(300)
                        .HasColumnType("character varying(300)")
                        .HasColumnName("display_name");

                    b.Property<string>("Email")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("email");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("Sub")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("sub");

                    b.HasKey("Id")
                        .HasName("pk_id_user");

                    b.HasIndex("DefaultTenantId")
                        .HasDatabaseName("ix_id_user_default_tenant_id");

                    b.HasIndex("Sub")
                        .IsUnique()
                        .HasDatabaseName("ix_id_user_sub");

                    b.ToTable("id_user");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabAgeGroup", b =>
                {
                    b.Property<int>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("integer")
                        .HasColumnName("id");

                    NpgsqlPropertyBuilderExtensions.UseIdentityByDefaultColumn(b.Property<int>("Id"));

                    b.Property<double>("AgeFrom")
                        .HasColumnType("double precision")
                        .HasColumnName("age_from");

                    b.Property<double>("AgeTo")
                        .HasColumnType("double precision")
                        .HasColumnName("age_to");

                    b.Property<string>("AgeUnit")
                        .IsRequired()
                        .HasMaxLength(8)
                        .HasColumnType("character varying(8)")
                        .HasColumnName("age_unit");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("name");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<int>("SortOrder")
                        .HasColumnType("integer")
                        .HasColumnName("sort_order");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_age_group");

                    b.HasIndex("TenantId", "Code")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_age_group_tenant_id_code");

                    b.ToTable("lab_age_group");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabAnalyzer", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<int>("AnalyzerTypeId")
                        .HasColumnType("integer")
                        .HasColumnName("analyzer_type_id");

                    b.Property<bool>("AutoQueryOrders")
                        .HasColumnType("boolean")
                        .HasColumnName("auto_query_orders");

                    b.Property<int>("AvgTatMinutes")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("integer")
                        .HasDefaultValue(30)
                        .HasColumnName("avg_tat_minutes");

                    b.Property<int>("BaudRate")
                        .HasColumnType("integer")
                        .HasColumnName("baud_rate");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("code");

                    b.Property<string>("ComPort")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("com_port");

                    b.Property<string>("ConnectionMode")
                        .IsRequired()
                        .HasMaxLength(8)
                        .HasColumnType("character varying(8)")
                        .HasColumnName("connection_mode");

                    b.Property<string>("ConnectorId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("connector_id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<int>("DataBits")
                        .HasColumnType("integer")
                        .HasColumnName("data_bits");

                    b.Property<Guid?>("DepartmentId")
                        .HasColumnType("uuid")
                        .HasColumnName("department_id");

                    b.Property<string>("FilePath")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("file_path");

                    b.Property<int>("FilePollSec")
                        .HasColumnType("integer")
                        .HasColumnName("file_poll_sec");

                    b.Property<string>("FlowControl")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("flow_control");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<bool>("IsOnline")
                        .HasColumnType("boolean")
                        .HasColumnName("is_online");

                    b.Property<bool>("IsTcpServer")
                        .HasColumnType("boolean")
                        .HasColumnName("is_tcp_server");

                    b.Property<string>("Kind")
                        .IsRequired()
                        .ValueGeneratedOnAdd()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasDefaultValue("ANALYZER")
                        .HasColumnName("kind");

                    b.Property<string>("LastError")
                        .HasMaxLength(1024)
                        .HasColumnType("character varying(1024)")
                        .HasColumnName("last_error");

                    b.Property<DateTime?>("LastMessageAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("last_message_at");

                    b.Property<string>("Location")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("location");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("name");

                    b.Property<DateTime?>("OfflineSince")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("offline_since");

                    b.Property<string>("Parity")
                        .IsRequired()
                        .HasMaxLength(8)
                        .HasColumnType("character varying(8)")
                        .HasColumnName("parity");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("ServiceStatus")
                        .IsRequired()
                        .ValueGeneratedOnAdd()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasDefaultValue("ACTIVE")
                        .HasColumnName("service_status");

                    b.Property<string>("StopBits")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("stop_bits");

                    b.Property<string>("TcpHost")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("tcp_host");

                    b.Property<int?>("TcpPort")
                        .HasColumnType("integer")
                        .HasColumnName("tcp_port");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_analyzer");

                    b.HasIndex("AnalyzerTypeId")
                        .HasDatabaseName("ix_lab_analyzer_analyzer_type_id");

                    b.HasIndex("ConnectorId")
                        .HasDatabaseName("ix_lab_analyzer_connector_id");

                    b.HasIndex("DepartmentId")
                        .HasDatabaseName("ix_lab_analyzer_department_id");

                    b.HasIndex("TenantId", "Code")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_analyzer_tenant_id_code");

                    b.ToTable("lab_analyzer");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabAnalyzerLockout", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Action")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("action");

                    b.Property<string>("AnalyzerId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("analyzer_id");

                    b.Property<string>("Cause")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("cause");

                    b.Property<string>("Comment")
                        .HasMaxLength(1024)
                        .HasColumnType("character varying(1024)")
                        .HasColumnName("comment");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("ProtocolText")
                        .HasColumnType("text")
                        .HasColumnName("protocol_text");

                    b.Property<string>("QcResultId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("qc_result_id");

                    b.Property<string>("Reason")
                        .IsRequired()
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("reason");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<DateTime?>("ResolvedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("resolved_at");

                    b.Property<string>("ResolvedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("resolved_by_id");

                    b.Property<DateTime>("StartedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("started_at");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("TestCode")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("test_code");

                    b.HasKey("Id")
                        .HasName("pk_lab_analyzer_lockout");

                    b.HasIndex("AnalyzerId")
                        .HasDatabaseName("ix_lab_analyzer_lockout_analyzer_id");

                    b.HasIndex("TenantId", "AnalyzerId", "ResolvedAt")
                        .HasDatabaseName("ix_lab_analyzer_lockout_tenant_id_analyzer_id_resolved_at");

                    b.ToTable("lab_analyzer_lockout");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabAnalyzerMessage", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("AnalyzerId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("analyzer_id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("Direction")
                        .IsRequired()
                        .HasMaxLength(4)
                        .HasColumnType("character varying(4)")
                        .HasColumnName("direction");

                    b.Property<string>("Error")
                        .HasMaxLength(1024)
                        .HasColumnType("character varying(1024)")
                        .HasColumnName("error");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<bool>("ParsedOk")
                        .HasColumnType("boolean")
                        .HasColumnName("parsed_ok");

                    b.Property<string>("Protocol")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("protocol");

                    b.Property<string>("RawText")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("raw_text");

                    b.Property<DateTime>("ReceivedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("received_at");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<int>("ResultsCount")
                        .HasColumnType("integer")
                        .HasColumnName("results_count");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_analyzer_message");

                    b.HasIndex("AnalyzerId")
                        .HasDatabaseName("ix_lab_analyzer_message_analyzer_id");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_analyzer_message_tenant_id");

                    b.ToTable("lab_analyzer_message");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabAnalyzerParameterMap", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("AnalyzerCode")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("analyzer_code");

                    b.Property<string>("AnalyzerId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("analyzer_id");

                    b.Property<double?>("AutoDilutionFactor")
                        .HasColumnType("double precision")
                        .HasColumnName("auto_dilution_factor");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<double>("Factor")
                        .HasColumnType("double precision")
                        .HasColumnName("factor");

                    b.Property<bool>("IsEnabled")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(true)
                        .HasColumnName("is_enabled");

                    b.Property<double?>("LinearityHigh")
                        .HasColumnType("double precision")
                        .HasColumnName("linearity_high");

                    b.Property<double?>("LinearityLow")
                        .HasColumnType("double precision")
                        .HasColumnName("linearity_low");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<double>("Offset")
                        .HasColumnType("double precision")
                        .HasColumnName("offset");

                    b.Property<int?>("Priority")
                        .HasColumnType("integer")
                        .HasColumnName("priority");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<bool>("RequiresDilution")
                        .HasColumnType("boolean")
                        .HasColumnName("requires_dilution");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("TestCode")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("test_code");

                    b.Property<string>("UnitOverride")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("unit_override");

                    b.HasKey("Id")
                        .HasName("pk_lab_analyzer_parameter_map");

                    b.HasIndex("AnalyzerId")
                        .HasDatabaseName("ix_lab_analyzer_parameter_map_analyzer_id");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_analyzer_parameter_map_tenant_id");

                    b.ToTable("lab_analyzer_parameter_map");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabAnalyzerService", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("AnalyzerId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("analyzer_id");

                    b.Property<int>("AvgTatMinutes")
                        .HasColumnType("integer")
                        .HasColumnName("avg_tat_minutes");

                    b.Property<int?>("BiomaterialTypeId")
                        .HasColumnType("integer")
                        .HasColumnName("biomaterial_type_id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("IsEnabled")
                        .HasColumnType("boolean")
                        .HasColumnName("is_enabled");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Note")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("note");

                    b.Property<int>("Priority")
                        .HasColumnType("integer")
                        .HasColumnName("priority");

                    b.Property<string>("ProfileId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("profile_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_analyzer_service");

                    b.HasIndex("AnalyzerId")
                        .HasDatabaseName("ix_lab_analyzer_service_analyzer_id");

                    b.HasIndex("ProfileId")
                        .HasDatabaseName("ix_lab_analyzer_service_profile_id");

                    b.HasIndex("TenantId", "AnalyzerId", "ProfileId")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_analyzer_service_tenant_id_analyzer_id_profile_id");

                    b.ToTable("lab_analyzer_service");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabAnalyzerType", b =>
                {
                    b.Property<int>("Id")
                        .HasColumnType("integer")
                        .HasColumnName("id");

                    b.Property<string>("BopBase64")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("bop_base64");

                    b.Property<string>("Category")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("category");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("code");

                    b.Property<bool>("ControlSum")
                        .HasColumnType("boolean")
                        .HasColumnName("control_sum");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("EopBase64")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("eop_base64");

                    b.Property<string>("ExchType")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("exch_type");

                    b.Property<bool>("FullText")
                        .HasColumnType("boolean")
                        .HasColumnName("full_text");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("Manufacturer")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("manufacturer");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("name");

                    b.Property<string>("OrderTemplate")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_template");

                    b.Property<string>("ParserKind")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("parser_kind");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<int>("SleepMs")
                        .HasColumnType("integer")
                        .HasColumnName("sleep_ms");

                    b.HasKey("Id")
                        .HasName("pk_lab_analyzer_type");

                    b.ToTable("lab_analyzer_type");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabAntibiotic", b =>
                {
                    b.Property<int>("Id")
                        .HasColumnType("integer")
                        .HasColumnName("id");

                    b.Property<string>("AtcCode")
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("atc_code");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<double?>("DefaultDiskContentMcg")
                        .HasColumnType("double precision")
                        .HasColumnName("default_disk_content_mcg");

                    b.Property<string>("EucastCode")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("eucast_code");

                    b.Property<string>("GroupName")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("group_name");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("name");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.HasKey("Id")
                        .HasName("pk_lab_antibiotic");

                    b.ToTable("lab_antibiotic");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabArchiveCell", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Barcode")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("barcode");

                    b.Property<int>("ColNum")
                        .HasColumnType("integer")
                        .HasColumnName("col_num");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("DisposalReason")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("disposal_reason");

                    b.Property<DateTime?>("DisposedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("disposed_at");

                    b.Property<DateTime?>("ExpiryAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("expiry_at");

                    b.Property<bool>("IsDisposed")
                        .HasColumnType("boolean")
                        .HasColumnName("is_disposed");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("RackId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("rack_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<int>("RowNum")
                        .HasColumnType("integer")
                        .HasColumnName("row_num");

                    b.Property<string>("SampleId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("sample_id");

                    b.Property<DateTime?>("StoredAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("stored_at");

                    b.Property<string>("StoredById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("stored_by_id");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_archive_cell");

                    b.HasIndex("RackId")
                        .HasDatabaseName("ix_lab_archive_cell_rack_id");

                    b.HasIndex("SampleId")
                        .HasDatabaseName("ix_lab_archive_cell_sample_id");

                    b.HasIndex("TenantId", "RackId", "RowNum", "ColNum")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_archive_cell_tenant_id_rack_id_row_num_col_num");

                    b.ToTable("lab_archive_cell");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabArchiveRack", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("code");

                    b.Property<int>("ColsCount")
                        .HasColumnType("integer")
                        .HasColumnName("cols_count");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("FreezerName")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("freezer_name");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("name");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("RoomNumber")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("room_number");

                    b.Property<int>("RowsCount")
                        .HasColumnType("integer")
                        .HasColumnName("rows_count");

                    b.Property<string>("ShelfNumber")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("shelf_number");

                    b.Property<double>("TemperatureCelsius")
                        .HasColumnType("double precision")
                        .HasColumnName("temperature_celsius");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_archive_rack");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_archive_rack_tenant_id");

                    b.ToTable("lab_archive_rack");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabAuditLog", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Action")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("action");

                    b.Property<string>("AfterJson")
                        .HasColumnType("text")
                        .HasColumnName("after_json");

                    b.Property<DateTime>("At")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("at");

                    b.Property<string>("BeforeJson")
                        .HasColumnType("text")
                        .HasColumnName("before_json");

                    b.Property<string>("Comment")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("comment");

                    b.Property<string>("Entity")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("entity");

                    b.Property<string>("EntityId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("entity_id");

                    b.Property<string>("Ip")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("ip");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("UserId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("user_id");

                    b.Property<string>("UserName")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("user_name");

                    b.HasKey("Id")
                        .HasName("pk_lab_audit_log");

                    b.HasIndex("TenantId", "At")
                        .HasDatabaseName("ix_lab_audit_log_tenant_id_at");

                    b.HasIndex("TenantId", "Entity", "EntityId")
                        .HasDatabaseName("ix_lab_audit_log_tenant_id_entity_entity_id");

                    b.ToTable("lab_audit_log");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabBiomaterialType", b =>
                {
                    b.Property<int>("Id")
                        .HasColumnType("integer")
                        .HasColumnName("id");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("DefaultContainer")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("default_container");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("name");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<int>("StabilityHours")
                        .HasColumnType("integer")
                        .HasColumnName("stability_hours");

                    b.Property<string>("TemperatureRegime")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("temperature_regime");

                    b.HasKey("Id")
                        .HasName("pk_lab_biomaterial_type");

                    b.ToTable("lab_biomaterial_type");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabCalibration", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<bool>("Accepted")
                        .HasColumnType("boolean")
                        .HasColumnName("accepted");

                    b.Property<string>("AnalyzerId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("analyzer_id");

                    b.Property<double?>("CalibrationValue")
                        .HasColumnType("double precision")
                        .HasColumnName("calibration_value");

                    b.Property<string>("CalibratorLot")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("calibrator_lot");

                    b.Property<string>("CalibratorName")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("calibrator_name");

                    b.Property<string>("Comment")
                        .HasMaxLength(1024)
                        .HasColumnType("character varying(1024)")
                        .HasColumnName("comment");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<DateTime>("NextDueAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("next_due_at");

                    b.Property<DateTime>("PerformedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("performed_at");

                    b.Property<string>("PerformedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("performed_by_id");

                    b.Property<string>("ReagentLotId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("reagent_lot_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("RejectReason")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("reject_reason");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("TestCode")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("test_code");

                    b.Property<string>("Unit")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("unit");

                    b.Property<DateTime>("ValidUntil")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("valid_until");

                    b.HasKey("Id")
                        .HasName("pk_lab_calibration");

                    b.HasIndex("AnalyzerId")
                        .HasDatabaseName("ix_lab_calibration_analyzer_id");

                    b.HasIndex("ReagentLotId")
                        .HasDatabaseName("ix_lab_calibration_reagent_lot_id");

                    b.HasIndex("TenantId", "AnalyzerId", "TestCode", "PerformedAt")
                        .HasDatabaseName("ix_lab_calibration_tenant_id_analyzer_id_test_code_performed_at");

                    b.ToTable("lab_calibration");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabCancelReason", b =>
                {
                    b.Property<int>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("integer")
                        .HasColumnName("id");

                    NpgsqlPropertyBuilderExtensions.UseIdentityByDefaultColumn(b.Property<int>("Id"));

                    b.Property<string>("Category")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("category");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("name");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<int>("SortOrder")
                        .HasColumnType("integer")
                        .HasColumnName("sort_order");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_cancel_reason");

                    b.HasIndex("TenantId", "Code")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_cancel_reason_tenant_id_code");

                    b.ToTable("lab_cancel_reason");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabCashRegister", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("AdapterCode")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("adapter_code");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<Guid?>("DepartmentId")
                        .HasColumnType("uuid")
                        .HasColumnName("department_id");

                    b.Property<string>("FiscalMode")
                        .IsRequired()
                        .HasMaxLength(8)
                        .HasColumnType("character varying(8)")
                        .HasColumnName("fiscal_mode");

                    b.Property<string>("FiscalNumber")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("fiscal_number");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("name");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_cash_register");

                    b.HasIndex("DepartmentId")
                        .HasDatabaseName("ix_lab_cash_register_department_id");

                    b.HasIndex("TenantId", "Code")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_cash_register_tenant_id_code");

                    b.HasIndex("TenantId", "DepartmentId")
                        .HasDatabaseName("ix_lab_cash_register_tenant_id_department_id");

                    b.ToTable("lab_cash_register");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabCashShift", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<DateTime?>("ClosedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("closed_at");

                    b.Property<string>("ClosedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("closed_by_id");

                    b.Property<decimal?>("ClosingCashActual")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("closing_cash_actual");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Note")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("note");

                    b.Property<string>("Number")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("number");

                    b.Property<DateTime>("OpenedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("opened_at");

                    b.Property<string>("OpenedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("opened_by_id");

                    b.Property<decimal>("OpeningCash")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("opening_cash");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("RegisterId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("register_id");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasMaxLength(8)
                        .HasColumnType("character varying(8)")
                        .HasColumnName("status");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("ZReportJson")
                        .HasColumnType("text")
                        .HasColumnName("z_report_json");

                    b.Property<int?>("ZReportNumber")
                        .HasColumnType("integer")
                        .HasColumnName("z_report_number");

                    b.HasKey("Id")
                        .HasName("pk_lab_cash_shift");

                    b.HasIndex("RegisterId")
                        .HasDatabaseName("ix_lab_cash_shift_register_id");

                    b.HasIndex("TenantId", "Number")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_cash_shift_tenant_id_number");

                    b.HasIndex("TenantId", "RegisterId")
                        .HasDatabaseName("ix_lab_cash_shift_tenant_id_register_id");

                    b.HasIndex("TenantId", "RegisterId", "Status")
                        .HasDatabaseName("ix_lab_cash_shift_tenant_id_register_id_status");

                    b.ToTable("lab_cash_shift");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabConclusionTemplate", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("name");

                    b.Property<string>("ProfileId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("profile_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("ServiceCatalogServiceId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("service_catalog_service_id");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("Text")
                        .IsRequired()
                        .HasMaxLength(4000)
                        .HasColumnType("character varying(4000)")
                        .HasColumnName("text");

                    b.HasKey("Id")
                        .HasName("pk_lab_conclusion_template");

                    b.HasIndex("TenantId", "Code")
                        .HasDatabaseName("ix_lab_conclusion_template_tenant_id_code");

                    b.ToTable("lab_conclusion_template");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabConnectorCommand", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("ConnectorId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("connector_id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<DateTime?>("DeliveredAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("delivered_at");

                    b.Property<bool>("IsDelivered")
                        .HasColumnType("boolean")
                        .HasColumnName("is_delivered");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Payload")
                        .HasColumnType("text")
                        .HasColumnName("payload");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("Type")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("type");

                    b.HasKey("Id")
                        .HasName("pk_lab_connector_command");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_connector_command_tenant_id");

                    b.ToTable("lab_connector_command");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabConnectorInstallation", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("ApiKeyHash")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("api_key_hash");

                    b.Property<int>("BufferedCount")
                        .HasColumnType("integer")
                        .HasColumnName("buffered_count");

                    b.Property<int>("ConfigVersion")
                        .HasColumnType("integer")
                        .HasColumnName("config_version");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<int>("HeartbeatIntervalSec")
                        .HasColumnType("integer")
                        .HasColumnName("heartbeat_interval_sec");

                    b.Property<string>("HostName")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("host_name");

                    b.Property<string>("InstallKey")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("install_key");

                    b.Property<bool>("InstallKeyUsed")
                        .HasColumnType("boolean")
                        .HasColumnName("install_key_used");

                    b.Property<DateTime?>("LastHeartbeatAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("last_heartbeat_at");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("name");

                    b.Property<string>("OsDescription")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("os_description");

                    b.Property<int>("PollIntervalSec")
                        .HasColumnType("integer")
                        .HasColumnName("poll_interval_sec");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<DateTime?>("RegisteredAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("registered_at");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("status");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<long>("UptimeSec")
                        .HasColumnType("bigint")
                        .HasColumnName("uptime_sec");

                    b.Property<string>("Version")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("version");

                    b.HasKey("Id")
                        .HasName("pk_lab_connector_installation");

                    b.HasIndex("ApiKeyHash")
                        .HasDatabaseName("ix_lab_connector_installation_api_key_hash");

                    b.HasIndex("InstallKey")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_connector_installation_install_key");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_connector_installation_tenant_id");

                    b.ToTable("lab_connector_installation");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabConnectorLog", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("AnalyzerId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("analyzer_id");

                    b.Property<DateTime>("At")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("at");

                    b.Property<string>("ConnectorId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("connector_id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("Level")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("level");

                    b.Property<string>("Message")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("message");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_connector_log");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_connector_log_tenant_id");

                    b.ToTable("lab_connector_log");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabCourierCheckpoint", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<Guid>("DepartmentId")
                        .HasColumnType("uuid")
                        .HasColumnName("department_id");

                    b.Property<string>("Kind")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("kind");

                    b.Property<string>("ManifestId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("manifest_id");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Note")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("note");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<DateTime>("ScannedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("scanned_at");

                    b.Property<string>("ScannedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("scanned_by_id");

                    b.Property<double?>("Temperature")
                        .HasColumnType("double precision")
                        .HasColumnName("temperature");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_courier_checkpoint");

                    b.HasIndex("DepartmentId")
                        .HasDatabaseName("ix_lab_courier_checkpoint_department_id");

                    b.HasIndex("ManifestId")
                        .HasDatabaseName("ix_lab_courier_checkpoint_manifest_id");

                    b.HasIndex("TenantId", "ManifestId", "ScannedAt")
                        .HasDatabaseName("ix_lab_courier_checkpoint_tenant_id_manifest_id_scanned_at");

                    b.ToTable("lab_courier_checkpoint");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabCourierRoute", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("code");

                    b.Property<string>("CourierName")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("courier_name");

                    b.Property<string>("CourierPhone")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("courier_phone");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<int?>("MaxTransitMinutes")
                        .HasColumnType("integer")
                        .HasColumnName("max_transit_minutes");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("name");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_courier_route");

                    b.HasIndex("TenantId", "Code")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_courier_route_tenant_id_code");

                    b.ToTable("lab_courier_route");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabCourierRoutePoint", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<Guid>("DepartmentId")
                        .HasColumnType("uuid")
                        .HasColumnName("department_id");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<int?>("PlannedOffsetMinutes")
                        .HasColumnType("integer")
                        .HasColumnName("planned_offset_minutes");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("RouteId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("route_id");

                    b.Property<int>("Seq")
                        .HasColumnType("integer")
                        .HasColumnName("seq");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_courier_route_point");

                    b.HasIndex("DepartmentId")
                        .HasDatabaseName("ix_lab_courier_route_point_department_id");

                    b.HasIndex("RouteId")
                        .HasDatabaseName("ix_lab_courier_route_point_route_id");

                    b.HasIndex("TenantId", "RouteId", "Seq")
                        .HasDatabaseName("ix_lab_courier_route_point_tenant_id_route_id_seq");

                    b.ToTable("lab_courier_route_point");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabCriticalAlert", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<DateTime?>("AcknowledgedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("acknowledged_at");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<DateTime>("DetectedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("detected_at");

                    b.Property<string>("DoctorChannels")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("doctor_channels");

                    b.Property<string>("DoctorEmployeeId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("doctor_employee_id");

                    b.Property<string>("DoctorName")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("doctor_name");

                    b.Property<DateTime?>("DoctorNotifiedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("doctor_notified_at");

                    b.Property<DateTime>("EscalateAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("escalate_at");

                    b.Property<DateTime?>("EscalatedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("escalated_at");

                    b.Property<string>("EscalatedToIds")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("escalated_to_ids");

                    b.Property<string>("Flag")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("flag");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Note")
                        .HasMaxLength(1024)
                        .HasColumnType("character varying(1024)")
                        .HasColumnName("note");

                    b.Property<string>("OrderId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_id");

                    b.Property<string>("OrderTestId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_test_id");

                    b.Property<string>("PanicCallId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("panic_call_id");

                    b.Property<string>("PatientId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("patient_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("ResultId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("result_id");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("status");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("TestCode")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("test_code");

                    b.HasKey("Id")
                        .HasName("pk_lab_critical_alert");

                    b.HasIndex("DoctorEmployeeId")
                        .HasDatabaseName("ix_lab_critical_alert_doctor_employee_id");

                    b.HasIndex("PatientId")
                        .HasDatabaseName("ix_lab_critical_alert_patient_id");

                    b.HasIndex("TenantId", "ResultId")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_critical_alert_tenant_id_result_id");

                    b.HasIndex("TenantId", "Status", "EscalateAt")
                        .HasDatabaseName("ix_lab_critical_alert_tenant_id_status_escalate_at");

                    b.ToTable("lab_critical_alert");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabCultureOrder", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CfuPerMl")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("cfu_per_ml");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("CultureMedium")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("culture_medium");

                    b.Property<string>("FinalMicroscopyDescription")
                        .HasColumnType("text")
                        .HasColumnName("final_microscopy_description");

                    b.Property<bool?>("GrowthDetected")
                        .HasColumnType("boolean")
                        .HasColumnName("growth_detected");

                    b.Property<string>("GrowthIntensity")
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("growth_intensity");

                    b.Property<int>("IncubationHoursRecommended")
                        .HasColumnType("integer")
                        .HasColumnName("incubation_hours_recommended");

                    b.Property<DateTime>("IncubationStart")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("incubation_start");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("OrderId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_id");

                    b.Property<string>("OrderTestId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_test_id");

                    b.Property<string>("PreliminaryReport")
                        .HasColumnType("text")
                        .HasColumnName("preliminary_report");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("SpecimenLocus")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("specimen_locus");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("status");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_culture_order");

                    b.HasIndex("OrderId")
                        .HasDatabaseName("ix_lab_culture_order_order_id");

                    b.HasIndex("OrderTestId")
                        .HasDatabaseName("ix_lab_culture_order_order_test_id");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_culture_order_tenant_id");

                    b.ToTable("lab_culture_order");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabEhealthExchangeLog", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<DateTime>("At")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("at");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<int>("DurationMs")
                        .HasColumnType("integer")
                        .HasColumnName("duration_ms");

                    b.Property<string>("Method")
                        .IsRequired()
                        .HasMaxLength(8)
                        .HasColumnType("character varying(8)")
                        .HasColumnName("method");

                    b.Property<string>("Mode")
                        .IsRequired()
                        .HasMaxLength(8)
                        .HasColumnType("character varying(8)")
                        .HasColumnName("mode");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("RequestJson")
                        .HasColumnType("text")
                        .HasColumnName("request_json");

                    b.Property<string>("ResponseJson")
                        .HasColumnType("text")
                        .HasColumnName("response_json");

                    b.Property<int?>("StatusCode")
                        .HasColumnType("integer")
                        .HasColumnName("status_code");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("Url")
                        .IsRequired()
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("url");

                    b.HasKey("Id")
                        .HasName("pk_lab_ehealth_exchange_log");

                    b.HasIndex("TenantId", "At")
                        .HasDatabaseName("ix_lab_ehealth_exchange_log_tenant_id_at");

                    b.ToTable("lab_ehealth_exchange_log");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabEhealthIntervention", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Category")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("category");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("code");

                    b.Property<string>("CodeSystem")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("code_system");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("name");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("ServiceGroup")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("service_group");

                    b.Property<string>("SourceVersion")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("source_version");

                    b.Property<DateTime?>("SyncedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("synced_on");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_ehealth_intervention");

                    b.HasIndex("TenantId", "Code")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_ehealth_intervention_tenant_id_code");

                    b.ToTable("lab_ehealth_intervention");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabEhealthSignSession", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<DateTime?>("CompletedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("completed_at");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("EmployeeId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("employee_id");

                    b.Property<string>("Error")
                        .HasMaxLength(1024)
                        .HasColumnType("character varying(1024)")
                        .HasColumnName("error");

                    b.Property<DateTime?>("ExpiresAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("expires_at");

                    b.Property<string>("KeySource")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("key_source");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("OrderIdsJson")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("order_ids_json");

                    b.Property<string>("ProviderSessionId")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("provider_session_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("ResultJson")
                        .HasColumnType("text")
                        .HasColumnName("result_json");

                    b.Property<string>("Signer")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("signer");

                    b.Property<string>("State")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("UserActionJson")
                        .HasColumnType("text")
                        .HasColumnName("user_action_json");

                    b.HasKey("Id")
                        .HasName("pk_lab_ehealth_sign_session");

                    b.HasIndex("TenantId", "EmployeeId", "State")
                        .HasDatabaseName("ix_lab_ehealth_sign_session_tenant_id_employee_id_state");

                    b.ToTable("lab_ehealth_sign_session");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabEhealthSpecimen", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("EhealthId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("ehealth_id");

                    b.Property<string>("JobId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("job_id");

                    b.Property<string>("LastError")
                        .HasMaxLength(1024)
                        .HasColumnType("character varying(1024)")
                        .HasColumnName("last_error");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("OrderId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_id");

                    b.Property<string>("PackageHash")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("package_hash");

                    b.Property<string>("PackageJson")
                        .HasColumnType("text")
                        .HasColumnName("package_json");

                    b.Property<string>("PatientId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("patient_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<DateTime?>("RegisteredAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("registered_at");

                    b.Property<string>("SampleId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("sample_id");

                    b.Property<string>("SignedBy")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("signed_by");

                    b.Property<string>("SignedData")
                        .HasColumnType("text")
                        .HasColumnName("signed_data");

                    b.Property<DateTime?>("SignedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("signed_on");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("status");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_ehealth_specimen");

                    b.HasIndex("SampleId")
                        .HasDatabaseName("ix_lab_ehealth_specimen_sample_id");

                    b.HasIndex("TenantId", "EhealthId")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_ehealth_specimen_tenant_id_ehealth_id");

                    b.HasIndex("TenantId", "SampleId")
                        .HasDatabaseName("ix_lab_ehealth_specimen_tenant_id_sample_id");

                    b.ToTable("lab_ehealth_specimen");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabEhealthSubmission", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<int>("Attempts")
                        .HasColumnType("integer")
                        .HasColumnName("attempts");

                    b.Property<string>("CertSerial")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("cert_serial");

                    b.Property<DateTime?>("CompletedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("completed_at");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("DiagnosticReportId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("diagnostic_report_id");

                    b.Property<string>("EhealthReportId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("ehealth_report_id");

                    b.Property<string>("JobId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("job_id");

                    b.Property<string>("Kind")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("kind");

                    b.Property<string>("LastError")
                        .HasMaxLength(1024)
                        .HasColumnType("character varying(1024)")
                        .HasColumnName("last_error");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<DateTime?>("NextAttemptAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("next_attempt_at");

                    b.Property<string>("OrderId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_id");

                    b.Property<string>("PackageHash")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("package_hash");

                    b.Property<string>("PackageJson")
                        .HasColumnType("text")
                        .HasColumnName("package_json");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("SignedBy")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("signed_by");

                    b.Property<string>("SignedByName")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("signed_by_name");

                    b.Property<string>("SignedData")
                        .HasColumnType("text")
                        .HasColumnName("signed_data");

                    b.Property<DateTime?>("SignedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("signed_on");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("status");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_ehealth_submission");

                    b.HasIndex("OrderId")
                        .HasDatabaseName("ix_lab_ehealth_submission_order_id");

                    b.HasIndex("TenantId", "OrderId", "Status")
                        .HasDatabaseName("ix_lab_ehealth_submission_tenant_id_order_id_status");

                    b.ToTable("lab_ehealth_submission");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabEmployeeSettings", b =>
                {
                    b.Property<string>("EmployeeId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("employee_id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("DigitalSignatureCertId")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("digital_signature_cert_id");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("LabRole")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("lab_role");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("PositionName")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("position_name");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("EmployeeId")
                        .HasName("pk_lab_employee_settings");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_employee_settings_tenant_id");

                    b.ToTable("lab_employee_settings");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabEucastBreakpoint", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<int>("AntibioticId")
                        .HasColumnType("integer")
                        .HasColumnName("antibiotic_id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("EucastVersion")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("eucast_version");

                    b.Property<string>("GuidanceNotes")
                        .HasColumnType("text")
                        .HasColumnName("guidance_notes");

                    b.Property<bool>("IntrinsicResistance")
                        .HasColumnType("boolean")
                        .HasColumnName("intrinsic_resistance");

                    b.Property<double?>("MicResistantGt")
                        .HasColumnType("double precision")
                        .HasColumnName("mic_resistant_gt");

                    b.Property<double?>("MicSusceptibleLe")
                        .HasColumnType("double precision")
                        .HasColumnName("mic_susceptible_le");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<int>("OrganismId")
                        .HasColumnType("integer")
                        .HasColumnName("organism_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<double?>("ZoneResistantLt")
                        .HasColumnType("double precision")
                        .HasColumnName("zone_resistant_lt");

                    b.Property<double?>("ZoneSusceptibleGe")
                        .HasColumnType("double precision")
                        .HasColumnName("zone_susceptible_ge");

                    b.HasKey("Id")
                        .HasName("pk_lab_eucast_breakpoint");

                    b.HasIndex("AntibioticId")
                        .HasDatabaseName("ix_lab_eucast_breakpoint_antibiotic_id");

                    b.HasIndex("OrganismId")
                        .HasDatabaseName("ix_lab_eucast_breakpoint_organism_id");

                    b.HasIndex("TenantId", "OrganismId", "AntibioticId", "EucastVersion")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_eucast_breakpoint_tenant_id_organism_id_antibiotic_id_eucast_version");

                    b.ToTable("lab_eucast_breakpoint");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabFinanceExport", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<decimal>("ChargesAmount")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("charges_amount");

                    b.Property<int>("ChargesCount")
                        .HasColumnType("integer")
                        .HasColumnName("charges_count");

                    b.Property<DateTime?>("ConfirmedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("confirmed_at");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("ExternalRef")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("external_ref");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Note")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("note");

                    b.Property<string>("Number")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("number");

                    b.Property<string>("PayloadJson")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("payload_json");

                    b.Property<decimal>("PaymentsAmount")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("payments_amount");

                    b.Property<int>("PaymentsCount")
                        .HasColumnType("integer")
                        .HasColumnName("payments_count");

                    b.Property<DateTime>("PeriodFrom")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("period_from");

                    b.Property<DateTime>("PeriodTo")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("period_to");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<DateTime?>("SentAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("sent_at");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("status");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_finance_export");

                    b.HasIndex("TenantId", "Number")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_finance_export_tenant_id_number");

                    b.ToTable("lab_finance_export");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabFiscalReceipt", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("AdapterCode")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("adapter_code");

                    b.Property<decimal>("Amount")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("amount");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("ErrorText")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("error_text");

                    b.Property<DateTime?>("FiscalAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("fiscal_at");

                    b.Property<string>("FiscalNumber")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("fiscal_number");

                    b.Property<string>("Kind")
                        .IsRequired()
                        .HasMaxLength(8)
                        .HasColumnType("character varying(8)")
                        .HasColumnName("kind");

                    b.Property<string>("Method")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("method");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("PaymentId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("payment_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("RegisterId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("register_id");

                    b.Property<string>("RequestJson")
                        .HasColumnType("text")
                        .HasColumnName("request_json");

                    b.Property<string>("ShiftId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("shift_id");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("status");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_fiscal_receipt");

                    b.HasIndex("PaymentId")
                        .HasDatabaseName("ix_lab_fiscal_receipt_payment_id");

                    b.HasIndex("TenantId", "PaymentId")
                        .HasDatabaseName("ix_lab_fiscal_receipt_tenant_id_payment_id");

                    b.HasIndex("TenantId", "ShiftId", "Status")
                        .HasDatabaseName("ix_lab_fiscal_receipt_tenant_id_shift_id_status");

                    b.ToTable("lab_fiscal_receipt");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabFixative", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<int>("MaxHours")
                        .HasColumnType("integer")
                        .HasColumnName("max_hours");

                    b.Property<int>("MinHours")
                        .HasColumnType("integer")
                        .HasColumnName("min_hours");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("name");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_fixative");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_fixative_tenant_id");

                    b.ToTable("lab_fixative");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabIcdo", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Axis")
                        .IsRequired()
                        .HasMaxLength(8)
                        .HasColumnType("character varying(8)")
                        .HasColumnName("axis");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("name");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("Version")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("version");

                    b.HasKey("Id")
                        .HasName("pk_dct_icdo");

                    b.HasIndex("TenantId", "Axis", "Code")
                        .IsUnique()
                        .HasDatabaseName("ix_dct_icdo_tenant_id_axis_code");

                    b.ToTable("dct_icdo");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabIhcReflexRule", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("MorphCodes")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("morph_codes");

                    b.Property<string>("Panel")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("panel");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("TopoFrom")
                        .IsRequired()
                        .HasMaxLength(8)
                        .HasColumnType("character varying(8)")
                        .HasColumnName("topo_from");

                    b.Property<string>("TopoTo")
                        .IsRequired()
                        .HasMaxLength(8)
                        .HasColumnType("character varying(8)")
                        .HasColumnName("topo_to");

                    b.Property<string>("Why")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("why");

                    b.HasKey("Id")
                        .HasName("pk_lab_ihc_reflex_rule");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_ihc_reflex_rule_tenant_id");

                    b.ToTable("lab_ihc_reflex_rule");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabInterventionMap", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("IndicatorSelectionMode")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("indicator_selection_mode");

                    b.Property<string>("InterventionId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("intervention_id");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<bool>("IsPathology")
                        .HasColumnType("boolean")
                        .HasColumnName("is_pathology");

                    b.Property<int>("MinSelected")
                        .HasColumnType("integer")
                        .HasColumnName("min_selected");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Note")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("note");

                    b.Property<string>("ProfileId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("profile_id");

                    b.Property<string>("Readiness")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("readiness");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_intervention_map");

                    b.HasIndex("InterventionId")
                        .HasDatabaseName("ix_lab_intervention_map_intervention_id");

                    b.HasIndex("ProfileId")
                        .HasDatabaseName("ix_lab_intervention_map_profile_id");

                    b.HasIndex("TenantId", "InterventionId")
                        .HasDatabaseName("ix_lab_intervention_map_tenant_id_intervention_id");

                    b.ToTable("lab_intervention_map");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabInterventionMapTest", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<int>("DisplayOrder")
                        .HasColumnType("integer")
                        .HasColumnName("display_order");

                    b.Property<bool>("IsDefault")
                        .HasColumnType("boolean")
                        .HasColumnName("is_default");

                    b.Property<bool>("IsRequired")
                        .HasColumnType("boolean")
                        .HasColumnName("is_required");

                    b.Property<string>("MapId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("map_id");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("TestId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("test_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_intervention_map_test");

                    b.HasIndex("MapId")
                        .HasDatabaseName("ix_lab_intervention_map_test_map_id");

                    b.HasIndex("TestId")
                        .HasDatabaseName("ix_lab_intervention_map_test_test_id");

                    b.HasIndex("TenantId", "MapId", "TestId")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_intervention_map_test_tenant_id_map_id_test_id");

                    b.ToTable("lab_intervention_map_test");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabInvoice", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<decimal>("Amount")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("amount");

                    b.Property<string>("ChargeIdsJson")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("charge_ids_json");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<DateTime>("IssuedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("issued_at");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Number")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("number");

                    b.Property<string>("OrderId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_id");

                    b.Property<DateTime?>("PaidAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("paid_at");

                    b.Property<string>("PayerId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("payer_id");

                    b.Property<DateTime?>("PeriodFrom")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("period_from");

                    b.Property<DateTime?>("PeriodTo")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("period_to");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("status");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_invoice");

                    b.HasIndex("PayerId")
                        .HasDatabaseName("ix_lab_invoice_payer_id");

                    b.HasIndex("TenantId", "Number")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_invoice_tenant_id_number");

                    b.ToTable("lab_invoice");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabIsolate", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("ColonyMorphology")
                        .HasColumnType("text")
                        .HasColumnName("colony_morphology");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("CultureOrderId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("culture_order_id");

                    b.Property<bool>("IsClinicallySignificant")
                        .HasColumnType("boolean")
                        .HasColumnName("is_clinically_significant");

                    b.Property<int>("IsolateNumber")
                        .HasColumnType("integer")
                        .HasColumnName("isolate_number");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<int>("OrganismId")
                        .HasColumnType("integer")
                        .HasColumnName("organism_id");

                    b.Property<string>("QuantitativeCount")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("quantitative_count");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("ResistancePhenotypes")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("resistance_phenotypes");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_isolate");

                    b.HasIndex("CultureOrderId")
                        .HasDatabaseName("ix_lab_isolate_culture_order_id");

                    b.HasIndex("OrganismId")
                        .HasDatabaseName("ix_lab_isolate_organism_id");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_isolate_tenant_id");

                    b.ToTable("lab_isolate");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabMethodType", b =>
                {
                    b.Property<int>("Id")
                        .HasColumnType("integer")
                        .HasColumnName("id");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("name");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.HasKey("Id")
                        .HasName("pk_lab_method_type");

                    b.ToTable("lab_method_type");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabMicroOrganism", b =>
                {
                    b.Property<int>("Id")
                        .HasColumnType("integer")
                        .HasColumnName("id");

                    b.Property<bool>("AlertCriticalOrganism")
                        .HasColumnType("boolean")
                        .HasColumnName("alert_critical_organism");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("code");

                    b.Property<string>("CommonName")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("common_name");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("GramStain")
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("gram_stain");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<bool>("IsOpportunistic")
                        .HasColumnType("boolean")
                        .HasColumnName("is_opportunistic");

                    b.Property<bool>("IsPathogen")
                        .HasColumnType("boolean")
                        .HasColumnName("is_pathogen");

                    b.Property<string>("Kingdom")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("kingdom");

                    b.Property<string>("LatinName")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("latin_name");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Morphology")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("morphology");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.HasKey("Id")
                        .HasName("pk_lab_micro_organism");

                    b.ToTable("lab_micro_organism");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabMisEventLog", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<DateTime>("At")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("at");

                    b.Property<int>("Attempts")
                        .HasColumnType("integer")
                        .HasColumnName("attempts");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<DateTime?>("DeliveredAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("delivered_at");

                    b.Property<string>("Event")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("event");

                    b.Property<int?>("HttpStatus")
                        .HasColumnType("integer")
                        .HasColumnName("http_status");

                    b.Property<string>("LastError")
                        .HasMaxLength(1024)
                        .HasColumnType("character varying(1024)")
                        .HasColumnName("last_error");

                    b.Property<string>("LockedBy")
                        .HasMaxLength(96)
                        .HasColumnType("character varying(96)")
                        .HasColumnName("locked_by");

                    b.Property<DateTime?>("LockedUntil")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("locked_until");

                    b.Property<string>("MisReferralId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("mis_referral_id");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<DateTime?>("NextAttemptAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("next_attempt_at");

                    b.Property<string>("OrderId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_id");

                    b.Property<string>("Payload")
                        .HasColumnType("text")
                        .HasColumnName("payload");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("status");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<DateTime?>("UpdatedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("updated_at");

                    b.HasKey("Id")
                        .HasName("pk_lab_mis_event_log");

                    b.HasIndex("TenantId", "OrderId", "At")
                        .HasDatabaseName("ix_lab_mis_event_log_tenant_id_order_id_at");

                    b.HasIndex("TenantId", "Status", "NextAttemptAt")
                        .HasDatabaseName("ix_lab_mis_event_log_tenant_id_status_next_attempt_at");

                    b.ToTable("lab_mis_event_log");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabNotifyChannel", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Channel")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("channel");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("IsEnabled")
                        .HasColumnType("boolean")
                        .HasColumnName("is_enabled");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_notify_channel");

                    b.HasIndex("TenantId", "Channel")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_notify_channel_tenant_id_channel");

                    b.ToTable("lab_notify_channel");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabNumerator", b =>
                {
                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("Code")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("code");

                    b.Property<string>("Mask")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("mask");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("name");

                    b.Property<bool>("ResetByPeriod")
                        .HasColumnType("boolean")
                        .HasColumnName("reset_by_period");

                    b.HasKey("TenantId", "Code")
                        .HasName("pk_lab_numerator");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_numerator_tenant_id");

                    b.ToTable("lab_numerator");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabOrder", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("AuthorizationNumber")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("authorization_number");

                    b.Property<string>("Bed")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("bed");

                    b.Property<string>("CancelReason")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("cancel_reason");

                    b.Property<string>("CancelReasonCode")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("cancel_reason_code");

                    b.Property<string>("CaseNo")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("case_no");

                    b.Property<string>("ClinicalNotes")
                        .HasColumnType("text")
                        .HasColumnName("clinical_notes");

                    b.Property<DateTime?>("CompletedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("completed_at");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<string>("CreatedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by_id");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<Guid?>("DepartmentId")
                        .HasColumnType("uuid")
                        .HasColumnName("department_id");

                    b.Property<string>("DiagnosticReportId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("diagnostic_report_id");

                    b.Property<DateTime?>("DistributedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("distributed_at");

                    b.Property<string>("DistributedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("distributed_by_id");

                    b.Property<string>("DistributionStatus")
                        .IsRequired()
                        .ValueGeneratedOnAdd()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasDefaultValue("NONE")
                        .HasColumnName("distribution_status");

                    b.Property<string>("DoctorId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("doctor_id");

                    b.Property<string>("EhealthReferralId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("ehealth_referral_id");

                    b.Property<string>("EhealthStatus")
                        .IsRequired()
                        .ValueGeneratedOnAdd()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasDefaultValue("NOT_SENT")
                        .HasColumnName("ehealth_status");

                    b.Property<string>("Icd10Code")
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("icd10_code");

                    b.Property<string>("InsurancePolicyNumber")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("insurance_policy_number");

                    b.Property<bool>("IsPregnant")
                        .HasColumnType("boolean")
                        .HasColumnName("is_pregnant");

                    b.Property<bool>("IsUrgentCito")
                        .HasColumnType("boolean")
                        .HasColumnName("is_urgent_cito");

                    b.Property<string>("LabDepartment")
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("lab_department");

                    b.Property<string>("MenstrualPhase")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("menstrual_phase");

                    b.Property<string>("MisHospitalizationId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("mis_hospitalization_id");

                    b.Property<string>("MisOperationId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("mis_operation_id");

                    b.Property<string>("MisReferralId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("mis_referral_id");

                    b.Property<string>("MisReferralNumber")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("mis_referral_number");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<DateTime>("OrderDatetime")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("order_datetime");

                    b.Property<string>("OrderNumber")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("order_number");

                    b.Property<bool>("PackageChangedByDoctor")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(false)
                        .HasColumnName("package_changed_by_doctor");

                    b.Property<string>("PackageCode")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("package_code");

                    b.Property<string>("PackageName")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("package_name");

                    b.Property<decimal>("PaidAmount")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("paid_amount");

                    b.Property<string>("PaperReferralId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("paper_referral_id");

                    b.Property<string>("PathologyKind")
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("pathology_kind");

                    b.Property<decimal>("PatientAmount")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("patient_amount");

                    b.Property<string>("PatientId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("patient_id");

                    b.Property<string>("PatientInsuranceId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("patient_insurance_id");

                    b.Property<decimal>("PayerAmount")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("payer_amount");

                    b.Property<string>("PayerId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("payer_id");

                    b.Property<DateTime?>("PlannedCollectionAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("planned_collection_at");

                    b.Property<int?>("PregnancyWeek")
                        .HasColumnType("integer")
                        .HasColumnName("pregnancy_week");

                    b.Property<bool>("PublishPending")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(false)
                        .HasColumnName("publish_pending");

                    b.Property<DateTime?>("PublishedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("published_at");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("ReferralContext")
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("referral_context");

                    b.Property<string>("ReferralType")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("referral_type");

                    b.Property<string>("ReferrerDoctorName")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("referrer_doctor_name");

                    b.Property<string>("ReferrerNumber")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("referrer_number");

                    b.Property<string>("ReferrerOrganizationEdrpou")
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("referrer_organization_edrpou");

                    b.Property<string>("ReferrerOrganizationName")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("referrer_organization_name");

                    b.Property<DateTime?>("ReleasedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("released_at");

                    b.Property<string>("ReleasedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("released_by_id");

                    b.Property<string>("RepeatOfOrderId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("repeat_of_order_id");

                    b.Property<Guid?>("RequesterId")
                        .HasColumnType("uuid")
                        .HasColumnName("requester_id");

                    b.Property<string>("RequestingDepartmentName")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("requesting_department_name");

                    b.Property<string>("Room")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("room");

                    b.Property<DateTime?>("SlaDueAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("sla_due_at");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("status");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<decimal>("TotalPrice")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("total_price");

                    b.Property<string>("VerifyToken")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("verify_token");

                    b.Property<string>("Ward")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("ward");

                    b.HasKey("Id")
                        .HasName("pk_lab_order");

                    b.HasIndex("DepartmentId")
                        .HasDatabaseName("ix_lab_order_department_id");

                    b.HasIndex("DiagnosticReportId")
                        .HasDatabaseName("ix_lab_order_diagnostic_report_id");

                    b.HasIndex("DoctorId")
                        .HasDatabaseName("ix_lab_order_doctor_id");

                    b.HasIndex("EhealthReferralId")
                        .HasDatabaseName("ix_lab_order_ehealth_referral_id");

                    b.HasIndex("PaperReferralId")
                        .HasDatabaseName("ix_lab_order_paper_referral_id");

                    b.HasIndex("PatientId")
                        .HasDatabaseName("ix_lab_order_patient_id");

                    b.HasIndex("PayerId")
                        .HasDatabaseName("ix_lab_order_payer_id");

                    b.HasIndex("RequesterId")
                        .HasDatabaseName("ix_lab_order_requester_id");

                    b.HasIndex("VerifyToken")
                        .HasDatabaseName("ix_lab_order_verify_token");

                    b.HasIndex("TenantId", "LabDepartment")
                        .HasDatabaseName("ix_lab_order_tenant_id_lab_department");

                    b.HasIndex("TenantId", "MisReferralId")
                        .HasDatabaseName("ix_lab_order_tenant_id_mis_referral_id");

                    b.HasIndex("TenantId", "OrderDatetime")
                        .HasDatabaseName("ix_lab_order_tenant_id_order_datetime");

                    b.HasIndex("TenantId", "OrderNumber")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_order_tenant_id_order_number");

                    b.HasIndex("TenantId", "ReferralType")
                        .HasDatabaseName("ix_lab_order_tenant_id_referral_type");

                    b.HasIndex("TenantId", "Status")
                        .HasDatabaseName("ix_lab_order_tenant_id_status");

                    b.ToTable("lab_order");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabOrderAttachment", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<byte[]>("Content")
                        .IsRequired()
                        .HasColumnType("bytea")
                        .HasColumnName("content");

                    b.Property<string>("ContentType")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("content_type");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("FileName")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("file_name");

                    b.Property<string>("Kind")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("kind");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("OrderId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_id");

                    b.Property<string>("PerformerId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("performer_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("SendOutId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("send_out_id");

                    b.Property<string>("Sha256")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("sha256");

                    b.Property<long>("SizeBytes")
                        .HasColumnType("bigint")
                        .HasColumnName("size_bytes");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<bool>("VisibleToPatient")
                        .HasColumnType("boolean")
                        .HasColumnName("visible_to_patient");

                    b.HasKey("Id")
                        .HasName("pk_lab_order_attachment");

                    b.HasIndex("OrderId")
                        .HasDatabaseName("ix_lab_order_attachment_order_id");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_order_attachment_tenant_id");

                    b.ToTable("lab_order_attachment");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabOrderCharge", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<decimal>("Amount")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("amount");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("ExportBatchId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("export_batch_id");

                    b.Property<bool>("IsNotCovered")
                        .HasColumnType("boolean")
                        .HasColumnName("is_not_covered");

                    b.Property<bool>("IsPatientChoice")
                        .HasColumnType("boolean")
                        .HasColumnName("is_patient_choice");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("name");

                    b.Property<string>("OrderId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_id");

                    b.Property<string>("PackageId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("package_id");

                    b.Property<decimal>("PatientAmount")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("patient_amount");

                    b.Property<decimal>("PayerAmount")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("payer_amount");

                    b.Property<string>("PayerId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("payer_id");

                    b.Property<string>("PayerKind")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("payer_kind");

                    b.Property<string>("PriceListId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("price_list_id");

                    b.Property<string>("ProfileId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("profile_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("TestId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("test_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_order_charge");

                    b.HasIndex("OrderId")
                        .HasDatabaseName("ix_lab_order_charge_order_id");

                    b.HasIndex("PayerId")
                        .HasDatabaseName("ix_lab_order_charge_payer_id");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_order_charge_tenant_id");

                    b.ToTable("lab_order_charge");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabOrderFavorite", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<int>("DisplayOrder")
                        .HasColumnType("integer")
                        .HasColumnName("display_order");

                    b.Property<string>("EmployeeId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("employee_id");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("name");

                    b.Property<string>("ProfileIdsJson")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("profile_ids_json");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("TestIdsJson")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("test_ids_json");

                    b.HasKey("Id")
                        .HasName("pk_lab_order_favorite");

                    b.HasIndex("TenantId", "EmployeeId")
                        .HasDatabaseName("ix_lab_order_favorite_tenant_id_employee_id");

                    b.ToTable("lab_order_favorite");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabOrderItem", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Comment")
                        .HasMaxLength(1024)
                        .HasColumnType("character varying(1024)")
                        .HasColumnName("comment");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<int>("DisplayOrder")
                        .HasColumnType("integer")
                        .HasColumnName("display_order");

                    b.Property<string>("EhealthServiceRequestId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("ehealth_service_request_id");

                    b.Property<string>("InterventionCode")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("intervention_code");

                    b.Property<string>("InterventionId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("intervention_id");

                    b.Property<string>("InterventionName")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("intervention_name");

                    b.Property<bool>("IsCito")
                        .HasColumnType("boolean")
                        .HasColumnName("is_cito");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("OrderId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_id");

                    b.Property<int?>("PackageItemNo")
                        .HasColumnType("integer")
                        .HasColumnName("package_item_no");

                    b.Property<string>("ProfileId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("profile_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("SelectionMode")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("selection_mode");

                    b.Property<string>("SelectionSource")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("selection_source");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("status");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_order_item");

                    b.HasIndex("InterventionId")
                        .HasDatabaseName("ix_lab_order_item_intervention_id");

                    b.HasIndex("OrderId")
                        .HasDatabaseName("ix_lab_order_item_order_id");

                    b.HasIndex("ProfileId")
                        .HasDatabaseName("ix_lab_order_item_profile_id");

                    b.HasIndex("TenantId", "InterventionId")
                        .HasDatabaseName("ix_lab_order_item_tenant_id_intervention_id");

                    b.HasIndex("TenantId", "OrderId")
                        .HasDatabaseName("ix_lab_order_item_tenant_id_order_id");

                    b.HasIndex("TenantId", "ProfileId")
                        .HasDatabaseName("ix_lab_order_item_tenant_id_profile_id");

                    b.ToTable("lab_order_item");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabOrderItemIndicator", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("IsAutoAdded")
                        .HasColumnType("boolean")
                        .HasColumnName("is_auto_added");

                    b.Property<bool>("IsRequired")
                        .HasColumnType("boolean")
                        .HasColumnName("is_required");

                    b.Property<bool>("IsSelected")
                        .HasColumnType("boolean")
                        .HasColumnName("is_selected");

                    b.Property<string>("ItemId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("item_id");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("OrderTestId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_test_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("SelectedBy")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("selected_by");

                    b.Property<DateTime?>("SelectedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("selected_on");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("TestCode")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("test_code");

                    b.Property<string>("TestId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("test_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_order_item_indicator");

                    b.HasIndex("ItemId")
                        .HasDatabaseName("ix_lab_order_item_indicator_item_id");

                    b.HasIndex("TenantId", "ItemId")
                        .HasDatabaseName("ix_lab_order_item_indicator_tenant_id_item_id");

                    b.ToTable("lab_order_item_indicator");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabOrderSample", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Barcode")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("barcode");

                    b.Property<int>("BiomaterialTypeId")
                        .HasColumnType("integer")
                        .HasColumnName("biomaterial_type_id");

                    b.Property<string>("CollectChecklistJson")
                        .HasColumnType("text")
                        .HasColumnName("collect_checklist_json");

                    b.Property<DateTime?>("CollectedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("collected_at");

                    b.Property<string>("CollectedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("collected_by_id");

                    b.Property<string>("ContainerType")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("container_type");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("CurrentStage")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("current_stage");

                    b.Property<int>("DerivationIndex")
                        .HasColumnType("integer")
                        .HasColumnName("derivation_index");

                    b.Property<string>("DerivationType")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("derivation_type");

                    b.Property<string>("ExternalBarcode")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("external_barcode");

                    b.Property<DateTime?>("ExternalBarcodeAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("external_barcode_at");

                    b.Property<string>("ExternalBarcodeById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("external_barcode_by_id");

                    b.Property<int>("GroupNumb")
                        .HasColumnType("integer")
                        .HasColumnName("group_numb");

                    b.Property<bool>("IsClotted")
                        .HasColumnType("boolean")
                        .HasColumnName("is_clotted");

                    b.Property<bool>("IsHemolyzed")
                        .HasColumnType("boolean")
                        .HasColumnName("is_hemolyzed");

                    b.Property<bool>("IsIcteric")
                        .HasColumnType("boolean")
                        .HasColumnName("is_icteric");

                    b.Property<bool>("IsInsufficientVolume")
                        .HasColumnType("boolean")
                        .HasColumnName("is_insufficient_volume");

                    b.Property<bool>("IsLipemic")
                        .HasColumnType("boolean")
                        .HasColumnName("is_lipemic");

                    b.Property<string>("LabSectionId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("lab_section_id");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("OrderId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_id");

                    b.Property<string>("ParentSampleId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("parent_sample_id");

                    b.Property<string>("PlanReasons")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("plan_reasons");

                    b.Property<DateTime?>("ReceivedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("received_at");

                    b.Property<string>("ReceivedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("received_by_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("RejectReason")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("reject_reason");

                    b.Property<string>("RejectReasonCode")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("reject_reason_code");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("status");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<int>("TubeTypeId")
                        .HasColumnType("integer")
                        .HasColumnName("tube_type_id");

                    b.Property<double?>("VolumeMl")
                        .HasColumnType("double precision")
                        .HasColumnName("volume_ml");

                    b.HasKey("Id")
                        .HasName("pk_lab_order_sample");

                    b.HasIndex("BiomaterialTypeId")
                        .HasDatabaseName("ix_lab_order_sample_biomaterial_type_id");

                    b.HasIndex("LabSectionId")
                        .HasDatabaseName("ix_lab_order_sample_lab_section_id");

                    b.HasIndex("OrderId")
                        .HasDatabaseName("ix_lab_order_sample_order_id");

                    b.HasIndex("ParentSampleId")
                        .HasDatabaseName("ix_lab_order_sample_parent_sample_id");

                    b.HasIndex("TubeTypeId")
                        .HasDatabaseName("ix_lab_order_sample_tube_type_id");

                    b.HasIndex("TenantId", "Barcode")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_order_sample_tenant_id_barcode");

                    b.HasIndex("TenantId", "ExternalBarcode")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_order_sample_tenant_id_external_barcode");

                    b.ToTable("lab_order_sample");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabOrderTest", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("AssignedAnalyzerId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("assigned_analyzer_id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<double?>("DilutionFactor")
                        .HasColumnType("double precision")
                        .HasColumnName("dilution_factor");

                    b.Property<int>("DisplayOrder")
                        .HasColumnType("integer")
                        .HasColumnName("display_order");

                    b.Property<DateTime?>("DistributedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("distributed_at");

                    b.Property<string>("DistributedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("distributed_by_id");

                    b.Property<DateTime?>("EnqueuedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("enqueued_on");

                    b.Property<bool>("IsReflex")
                        .HasColumnType("boolean")
                        .HasColumnName("is_reflex");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("OrderId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_id");

                    b.Property<string>("OrderItemId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_item_id");

                    b.Property<string>("PerformerId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("performer_id");

                    b.Property<string>("ProfileId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("profile_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("ReflexFromTestId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("reflex_from_test_id");

                    b.Property<bool>("ReflexNeedsConfirmation")
                        .HasColumnType("boolean")
                        .HasColumnName("reflex_needs_confirmation");

                    b.Property<string>("RejectReason")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("reject_reason");

                    b.Property<DateTime?>("ReleasedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("released_at");

                    b.Property<int>("RerunCount")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("integer")
                        .HasDefaultValue(0)
                        .HasColumnName("rerun_count");

                    b.Property<string>("RoutedBy")
                        .HasMaxLength(8)
                        .HasColumnType("character varying(8)")
                        .HasColumnName("routed_by");

                    b.Property<string>("RoutingStatus")
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("routing_status");

                    b.Property<string>("SampleId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("sample_id");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("status");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("TestCode")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("test_code");

                    b.Property<string>("TestId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("test_id");

                    b.Property<string>("TestName")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("test_name");

                    b.HasKey("Id")
                        .HasName("pk_lab_order_test");

                    b.HasIndex("AssignedAnalyzerId")
                        .HasDatabaseName("ix_lab_order_test_assigned_analyzer_id");

                    b.HasIndex("OrderId")
                        .HasDatabaseName("ix_lab_order_test_order_id");

                    b.HasIndex("PerformerId")
                        .HasDatabaseName("ix_lab_order_test_performer_id");

                    b.HasIndex("ProfileId")
                        .HasDatabaseName("ix_lab_order_test_profile_id");

                    b.HasIndex("SampleId")
                        .HasDatabaseName("ix_lab_order_test_sample_id");

                    b.HasIndex("TestId")
                        .HasDatabaseName("ix_lab_order_test_test_id");

                    b.HasIndex("TenantId", "ReleasedAt")
                        .HasDatabaseName("ix_lab_order_test_tenant_id_released_at");

                    b.HasIndex("TenantId", "Status")
                        .HasDatabaseName("ix_lab_order_test_tenant_id_status");

                    b.HasIndex("TenantId", "TestCode")
                        .HasDatabaseName("ix_lab_order_test_tenant_id_test_code");

                    b.HasIndex("TenantId", "AssignedAnalyzerId", "Status")
                        .HasDatabaseName("ix_lab_order_test_tenant_id_assigned_analyzer_id_status");

                    b.ToTable("lab_order_test");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPanicCall", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Comments")
                        .HasMaxLength(1024)
                        .HasColumnType("character varying(1024)")
                        .HasColumnName("comments");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("Department")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("department");

                    b.Property<string>("DoctorNotifiedName")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("doctor_notified_name");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<DateTime>("NotifiedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("notified_at");

                    b.Property<string>("NotifiedById")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("notified_by_id");

                    b.Property<string>("OrderId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_id");

                    b.Property<string>("PatientName")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("patient_name");

                    b.Property<string>("Phone")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("phone");

                    b.Property<bool>("ReadbackConfirmed")
                        .HasColumnType("boolean")
                        .HasColumnName("readback_confirmed");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("ResultId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("result_id");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("TestCode")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("test_code");

                    b.Property<string>("Value")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("value");

                    b.HasKey("Id")
                        .HasName("pk_lab_panic_call");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_panic_call_tenant_id");

                    b.ToTable("lab_panic_call");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPartnerAccess", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<DateTime>("ExpiresAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("expires_at");

                    b.Property<string>("IssuedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("issued_by_id");

                    b.Property<string>("IssuedTo")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("issued_to");

                    b.Property<string>("KeyHash")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("key_hash");

                    b.Property<string>("KeyHint")
                        .IsRequired()
                        .HasMaxLength(8)
                        .HasColumnType("character varying(8)")
                        .HasColumnName("key_hint");

                    b.Property<string>("Kind")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("kind");

                    b.Property<DateTime?>("LastUsedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("last_used_at");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<DateTime?>("RevokedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("revoked_at");

                    b.Property<string>("RevokedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("revoked_by_id");

                    b.Property<string>("SubjectId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("subject_id");

                    b.Property<string>("SubjectName")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("subject_name");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_partner_access");

                    b.HasIndex("KeyHash")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_partner_access_key_hash");

                    b.HasIndex("TenantId", "Kind", "SubjectId")
                        .HasDatabaseName("ix_lab_partner_access_tenant_id_kind_subject_id");

                    b.ToTable("lab_partner_access");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPathBlock", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Barcode")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("barcode");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("IsExternal")
                        .HasColumnType("boolean")
                        .HasColumnName("is_external");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("ObjectId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("object_id");

                    b.Property<string>("OrderId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_id");

                    b.Property<int>("Pieces")
                        .HasColumnType("integer")
                        .HasColumnName("pieces");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("RoomId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("room_id");

                    b.Property<string>("Stage")
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("stage");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("status");

                    b.Property<string>("StorageLocation")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("storage_location");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("Track")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("track");

                    b.HasKey("Id")
                        .HasName("pk_lab_path_block");

                    b.HasIndex("ObjectId")
                        .HasDatabaseName("ix_lab_path_block_object_id");

                    b.HasIndex("RoomId")
                        .HasDatabaseName("ix_lab_path_block_room_id");

                    b.HasIndex("TenantId", "Barcode")
                        .HasDatabaseName("ix_lab_path_block_tenant_id_barcode");

                    b.HasIndex("TenantId", "ObjectId")
                        .HasDatabaseName("ix_lab_path_block_tenant_id_object_id");

                    b.HasIndex("TenantId", "OrderId")
                        .HasDatabaseName("ix_lab_path_block_tenant_id_order_id");

                    b.HasIndex("TenantId", "RoomId")
                        .HasDatabaseName("ix_lab_path_block_tenant_id_room_id");

                    b.ToTable("lab_path_block");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPathCitoNotice", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("Method")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("method");

                    b.Property<int>("MinutesFromReceipt")
                        .HasColumnType("integer")
                        .HasColumnName("minutes_from_receipt");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("NotifiedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("notified_by_id");

                    b.Property<string>("NotifiedPerson")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("notified_person");

                    b.Property<string>("OrderId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_id");

                    b.Property<bool>("ReadBack")
                        .HasColumnType("boolean")
                        .HasColumnName("read_back");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("Text")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("text");

                    b.HasKey("Id")
                        .HasName("pk_lab_path_cito_notice");

                    b.HasIndex("TenantId", "OrderId")
                        .HasDatabaseName("ix_lab_path_cito_notice_tenant_id_order_id");

                    b.ToTable("lab_path_cito_notice");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPathCytoItem", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<bool>("IsHigh")
                        .HasColumnType("boolean")
                        .HasColumnName("is_high");

                    b.Property<bool>("IsNormal")
                        .HasColumnType("boolean")
                        .HasColumnName("is_normal");

                    b.Property<string>("Kind")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("kind");

                    b.Property<string>("Materials")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("materials");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("name");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<int>("SortOrder")
                        .HasColumnType("integer")
                        .HasColumnName("sort_order");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_path_cyto_item");

                    b.HasIndex("TenantId", "Kind", "Code")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_path_cyto_item_tenant_id_kind_code");

                    b.ToTable("lab_path_cyto_item");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPathDevice", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("Kind")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("kind");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("name");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_path_device");

                    b.HasIndex("TenantId", "Code")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_path_device_tenant_id_code");

                    b.ToTable("lab_path_device");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPathDispatch", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Address")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("address");

                    b.Property<string>("Channel")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("channel");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("Error")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("error");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("OrderId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("ReportId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("report_id");

                    b.Property<string>("RequestedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("requested_by_id");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("status");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_path_dispatch");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_path_dispatch_tenant_id");

                    b.ToTable("lab_path_dispatch");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPathIhcResult", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("Marker")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("marker");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("ReportId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("report_id");

                    b.Property<string>("ResultText")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("result_text");

                    b.Property<string>("Score")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("score");

                    b.Property<string>("SlideId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("slide_id");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("Unit")
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("unit");

                    b.HasKey("Id")
                        .HasName("pk_lab_path_ihc_result");

                    b.HasIndex("ReportId")
                        .HasDatabaseName("ix_lab_path_ihc_result_report_id");

                    b.HasIndex("TenantId", "ReportId")
                        .HasDatabaseName("ix_lab_path_ihc_result_tenant_id_report_id");

                    b.ToTable("lab_path_ihc_result");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPathIssue", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("BlockId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("block_id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("Document")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("document");

                    b.Property<DateTime?>("DueBack")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("due_back");

                    b.Property<DateTime>("IssuedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("issued_at");

                    b.Property<string>("IssuedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("issued_by_id");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("OrderId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_id");

                    b.Property<string>("Purpose")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("purpose");

                    b.Property<string>("Recipient")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("recipient");

                    b.Property<string>("RecipientUnit")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("recipient_unit");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<DateTime?>("ReturnedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("returned_at");

                    b.Property<string>("Scope")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("scope");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_path_issue");

                    b.HasIndex("TenantId", "BlockId", "ReturnedAt")
                        .HasDatabaseName("ix_lab_path_issue_tenant_id_block_id_returned_at");

                    b.ToTable("lab_path_issue");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPathMaterialType", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<decimal>("BasePrice")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("base_price");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("name");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("ServiceGroup")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("service_group");

                    b.Property<int>("SlaDays")
                        .HasColumnType("integer")
                        .HasColumnName("sla_days");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_path_material_type");

                    b.HasIndex("TenantId", "Code")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_path_material_type_tenant_id_code");

                    b.ToTable("lab_path_material_type");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPathObject", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<bool>("Accepted")
                        .HasColumnType("boolean")
                        .HasColumnName("accepted");

                    b.Property<string>("Barcode")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("barcode");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("Description")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("description");

                    b.Property<int>("DisplayOrder")
                        .HasColumnType("integer")
                        .HasColumnName("display_order");

                    b.Property<DateTime?>("FixationStartAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("fixation_start_at");

                    b.Property<string>("Fixative")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("fixative");

                    b.Property<int>("Fragments")
                        .HasColumnType("integer")
                        .HasColumnName("fragments");

                    b.Property<bool>("IsExternal")
                        .HasColumnType("boolean")
                        .HasColumnName("is_external");

                    b.Property<bool>("IsLabeled")
                        .HasColumnType("boolean")
                        .HasColumnName("is_labeled");

                    b.Property<string>("Letter")
                        .IsRequired()
                        .HasMaxLength(4)
                        .HasColumnType("character varying(4)")
                        .HasColumnName("letter");

                    b.Property<string>("Localization")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("localization");

                    b.Property<string>("Mark")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("mark");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("OrderId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("RejectReason")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("reject_reason");

                    b.Property<string>("RemainderNote")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("remainder_note");

                    b.Property<string>("RemainderState")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("remainder_state");

                    b.Property<DateTime?>("TakenAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("taken_at");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_path_object");

                    b.HasIndex("TenantId", "Barcode")
                        .HasDatabaseName("ix_lab_path_object_tenant_id_barcode");

                    b.HasIndex("TenantId", "OrderId")
                        .HasDatabaseName("ix_lab_path_object_tenant_id_order_id");

                    b.ToTable("lab_path_object");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPathPrice", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<decimal>("Amount")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("amount");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("name");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_path_price");

                    b.HasIndex("TenantId", "Code")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_path_price_tenant_id_code");

                    b.ToTable("lab_path_price");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPathReferral", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<DateTime?>("AcceptedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("accepted_at");

                    b.Property<string>("AcceptedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("accepted_by_id");

                    b.Property<string>("AssistantId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("assistant_id");

                    b.Property<string>("AssistantName")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("assistant_name");

                    b.Property<string>("BiopsyKind")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("biopsy_kind");

                    b.Property<string>("CitoDiscrepancy")
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("cito_discrepancy");

                    b.Property<string>("CitoDiscrepancyNote")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("cito_discrepancy_note");

                    b.Property<DateTime?>("CitoNotifiedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("cito_notified_at");

                    b.Property<string>("ClinicalData")
                        .HasColumnType("text")
                        .HasColumnName("clinical_data");

                    b.Property<string>("ClinicalDxIcd10")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("clinical_dx_icd10");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<int?>("CycleDay")
                        .HasColumnType("integer")
                        .HasColumnName("cycle_day");

                    b.Property<string>("CytoMaterial")
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("cyto_material");

                    b.Property<string>("DoubleSignReason")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("double_sign_reason");

                    b.Property<int>("ExternalBlocks")
                        .HasColumnType("integer")
                        .HasColumnName("external_blocks");

                    b.Property<DateTime?>("ExternalDate")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("external_date");

                    b.Property<string>("ExternalInstitution")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("external_institution");

                    b.Property<string>("ExternalNumber")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("external_number");

                    b.Property<int>("ExternalSlides")
                        .HasColumnType("integer")
                        .HasColumnName("external_slides");

                    b.Property<string>("Form014Json")
                        .HasColumnType("text")
                        .HasColumnName("form014_json");

                    b.Property<string>("GrossById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("gross_by_id");

                    b.Property<DateTime?>("GrossFinishedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("gross_finished_at");

                    b.Property<string>("IntakeStatus")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("intake_status");

                    b.Property<DateTime?>("LastMenstrualDate")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("last_menstrual_date");

                    b.Property<string>("Macro")
                        .HasColumnType("text")
                        .HasColumnName("macro");

                    b.Property<string>("MarkingText")
                        .HasMaxLength(1024)
                        .HasColumnType("character varying(1024)")
                        .HasColumnName("marking_text");

                    b.Property<string>("MedicalCardNo")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("medical_card_no");

                    b.Property<string>("MenopauseState")
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("menopause_state");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("OperationText")
                        .HasMaxLength(1024)
                        .HasColumnType("character varying(1024)")
                        .HasColumnName("operation_text");

                    b.Property<string>("OrderId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_id");

                    b.Property<string>("PathologistId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("pathologist_id");

                    b.Property<string>("PathologistName")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("pathologist_name");

                    b.Property<DateTime?>("PreparedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("prepared_at");

                    b.Property<decimal>("Price")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("price");

                    b.Property<string>("PrimaryCaseNo")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("primary_case_no");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("ReferringDepartment")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("referring_department");

                    b.Property<string>("ReferringDoctor")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("referring_doctor");

                    b.Property<string>("RejectComment")
                        .HasMaxLength(1024)
                        .HasColumnType("character varying(1024)")
                        .HasColumnName("reject_comment");

                    b.Property<string>("RejectReason")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("reject_reason");

                    b.Property<string>("ResultEmail")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("result_email");

                    b.Property<string>("ScreenAssessment")
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("screen_assessment");

                    b.Property<string>("ScreenNote")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("screen_note");

                    b.Property<DateTime?>("ScreenedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("screened_at");

                    b.Property<string>("ScreenerId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("screener_id");

                    b.Property<string>("ScreenerName")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("screener_name");

                    b.Property<string>("Stage")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("stage");

                    b.Property<string>("TemplateName")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("template_name");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_path_referral");

                    b.HasIndex("AssistantId")
                        .HasDatabaseName("ix_lab_path_referral_assistant_id");

                    b.HasIndex("OrderId")
                        .HasDatabaseName("ix_lab_path_referral_order_id");

                    b.HasIndex("PathologistId")
                        .HasDatabaseName("ix_lab_path_referral_pathologist_id");

                    b.HasIndex("TenantId", "AssistantId")
                        .HasDatabaseName("ix_lab_path_referral_tenant_id_assistant_id");

                    b.HasIndex("TenantId", "IntakeStatus")
                        .HasDatabaseName("ix_lab_path_referral_tenant_id_intake_status");

                    b.HasIndex("TenantId", "OrderId")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_path_referral_tenant_id_order_id");

                    b.HasIndex("TenantId", "PathologistId")
                        .HasDatabaseName("ix_lab_path_referral_tenant_id_pathologist_id");

                    b.ToTable("lab_path_referral");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPathRejectReason", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("name");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_path_reject_reason");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_path_reject_reason_tenant_id");

                    b.ToTable("lab_path_reject_reason");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPathReport", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("AddendumType")
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("addendum_type");

                    b.Property<string>("Adequacy")
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("adequacy");

                    b.Property<bool>("ChangesDiagnosis")
                        .HasColumnType("boolean")
                        .HasColumnName("changes_diagnosis");

                    b.Property<string>("ConclusionText")
                        .HasColumnType("text")
                        .HasColumnName("conclusion_text");

                    b.Property<string>("ConsultantName")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("consultant_name");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("CytoCategory")
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("cyto_category");

                    b.Property<string>("FirstSignatureRef")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("first_signature_ref");

                    b.Property<DateTime?>("FirstSignedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("first_signed_at");

                    b.Property<string>("FirstSignedBy")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("first_signed_by");

                    b.Property<string>("FirstSignedByName")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("first_signed_by_name");

                    b.Property<string>("Grade")
                        .HasMaxLength(8)
                        .HasColumnType("character varying(8)")
                        .HasColumnName("grade");

                    b.Property<string>("Icd10")
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("icd10");

                    b.Property<string>("IcdoMorph")
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("icdo_morph");

                    b.Property<string>("IcdoTopo")
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("icdo_topo");

                    b.Property<bool>("IsPreliminarySent")
                        .HasColumnType("boolean")
                        .HasColumnName("is_preliminary_sent");

                    b.Property<string>("Kind")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("kind");

                    b.Property<int?>("LnPositive")
                        .HasColumnType("integer")
                        .HasColumnName("ln_positive");

                    b.Property<int?>("LnTotal")
                        .HasColumnType("integer")
                        .HasColumnName("ln_total");

                    b.Property<bool?>("Lvi")
                        .HasColumnType("boolean")
                        .HasColumnName("lvi");

                    b.Property<string>("Macro")
                        .HasColumnType("text")
                        .HasColumnName("macro");

                    b.Property<string>("Margin")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("margin");

                    b.Property<string>("Micro")
                        .HasColumnType("text")
                        .HasColumnName("micro");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("OrderId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_id");

                    b.Property<string>("Pn")
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("pn");

                    b.Property<bool?>("Pni")
                        .HasColumnType("boolean")
                        .HasColumnName("pni");

                    b.Property<string>("Pt")
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("pt");

                    b.Property<string>("Reason")
                        .HasMaxLength(1024)
                        .HasColumnType("character varying(1024)")
                        .HasColumnName("reason");

                    b.Property<string>("Recommendation")
                        .HasMaxLength(1024)
                        .HasColumnType("character varying(1024)")
                        .HasColumnName("recommendation");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("SignatureRef")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("signature_ref");

                    b.Property<DateTime?>("SignedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("signed_at");

                    b.Property<string>("SignedBy")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("signed_by");

                    b.Property<string>("SignedByName")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("signed_by_name");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<int>("Version")
                        .HasColumnType("integer")
                        .HasColumnName("version");

                    b.HasKey("Id")
                        .HasName("pk_lab_path_report");

                    b.HasIndex("TenantId", "OrderId", "Version")
                        .HasDatabaseName("ix_lab_path_report_tenant_id_order_id_version");

                    b.ToTable("lab_path_report");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPathSendOut", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<int?>("AddendumVersion")
                        .HasColumnType("integer")
                        .HasColumnName("addendum_version");

                    b.Property<string>("BlockId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("block_id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<DateTime?>("DueAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("due_at");

                    b.Property<string>("ExternalNumber")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("external_number");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Note")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("note");

                    b.Property<string>("OrderId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_id");

                    b.Property<string>("PerformerId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("performer_id");

                    b.Property<string>("Purpose")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("purpose");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("ResultText")
                        .HasColumnType("text")
                        .HasColumnName("result_text");

                    b.Property<DateTime?>("ReturnedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("returned_at");

                    b.Property<DateTime>("SentAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("sent_at");

                    b.Property<string>("SentById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("sent_by_id");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("status");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_path_sendout");

                    b.HasIndex("PerformerId")
                        .HasDatabaseName("ix_lab_path_sendout_performer_id");

                    b.HasIndex("TenantId", "OrderId")
                        .HasDatabaseName("ix_lab_path_sendout_tenant_id_order_id");

                    b.HasIndex("TenantId", "PerformerId")
                        .HasDatabaseName("ix_lab_path_sendout_tenant_id_performer_id");

                    b.HasIndex("TenantId", "BlockId", "Status")
                        .HasDatabaseName("ix_lab_path_sendout_tenant_id_block_id_status");

                    b.ToTable("lab_path_sendout");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPathSlide", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("AntibodyLot")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("antibody_lot");

                    b.Property<string>("Barcode")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("barcode");

                    b.Property<string>("BlockId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("block_id");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(24)
                        .HasColumnType("character varying(24)")
                        .HasColumnName("code");

                    b.Property<DateTime?>("ControlAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("control_at");

                    b.Property<string>("ControlResult")
                        .HasMaxLength(8)
                        .HasColumnType("character varying(8)")
                        .HasColumnName("control_result");

                    b.Property<DateTime?>("CoveredAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("covered_at");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("DisposeReason")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("dispose_reason");

                    b.Property<DateTime?>("DisposedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("disposed_at");

                    b.Property<bool>("IsExternal")
                        .HasColumnType("boolean")
                        .HasColumnName("is_external");

                    b.Property<bool>("IsIhc")
                        .HasColumnType("boolean")
                        .HasColumnName("is_ihc");

                    b.Property<string>("Marker")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("marker");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("OrderId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_id");

                    b.Property<string>("OrderedFrom")
                        .HasMaxLength(8)
                        .HasColumnType("character varying(8)")
                        .HasColumnName("ordered_from");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("ReplacesSlideId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("replaces_slide_id");

                    b.Property<string>("StainMethod")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("stain_method");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("status");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<DateTime?>("WsiAttachedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("wsi_attached_at");

                    b.Property<string>("WsiAttachedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("wsi_attached_by_id");

                    b.Property<string>("WsiFormat")
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("wsi_format");

                    b.Property<int?>("WsiMagnification")
                        .HasColumnType("integer")
                        .HasColumnName("wsi_magnification");

                    b.Property<string>("WsiNote")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("wsi_note");

                    b.Property<DateTime?>("WsiScannedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("wsi_scanned_at");

                    b.Property<string>("WsiScanner")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("wsi_scanner");

                    b.Property<string>("WsiUrl")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("wsi_url");

                    b.HasKey("Id")
                        .HasName("pk_lab_path_slide");

                    b.HasIndex("BlockId")
                        .HasDatabaseName("ix_lab_path_slide_block_id");

                    b.HasIndex("TenantId", "Barcode")
                        .HasDatabaseName("ix_lab_path_slide_tenant_id_barcode");

                    b.HasIndex("TenantId", "BlockId")
                        .HasDatabaseName("ix_lab_path_slide_tenant_id_block_id");

                    b.HasIndex("TenantId", "OrderId")
                        .HasDatabaseName("ix_lab_path_slide_tenant_id_order_id");

                    b.ToTable("lab_path_slide");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPathStageLog", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("BlockId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("block_id");

                    b.Property<string>("Comment")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("comment");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("Device")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("device");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("OrderId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_id");

                    b.Property<DateTime>("PerformedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("performed_at");

                    b.Property<string>("PerformedBy")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("performed_by");

                    b.Property<string>("PerformedByName")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("performed_by_name");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("SlideId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("slide_id");

                    b.Property<string>("Stage")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("stage");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_path_stage_log");

                    b.HasIndex("TenantId", "OrderId", "PerformedAt")
                        .HasDatabaseName("ix_lab_path_stage_log_tenant_id_order_id_performed_at");

                    b.ToTable("lab_path_stage_log");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPathStorageRoom", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("name");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_path_storage_room");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_path_storage_room_tenant_id");

                    b.ToTable("lab_path_storage_room");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPathTemplate", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("Macro")
                        .HasColumnType("text")
                        .HasColumnName("macro");

                    b.Property<string>("Micro")
                        .HasColumnType("text")
                        .HasColumnName("micro");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("name");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_path_template");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_path_template_tenant_id");

                    b.ToTable("lab_path_template");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPatientConsent", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<DateTime?>("GrantedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("granted_at");

                    b.Property<bool>("IsGranted")
                        .HasColumnType("boolean")
                        .HasColumnName("is_granted");

                    b.Property<string>("Kind")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("kind");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Note")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("note");

                    b.Property<string>("PatientId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("patient_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("RecordedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("recorded_by_id");

                    b.Property<DateTime?>("RevokedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("revoked_at");

                    b.Property<string>("Source")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("source");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_patient_consent");

                    b.HasIndex("PatientId")
                        .HasDatabaseName("ix_lab_patient_consent_patient_id");

                    b.HasIndex("TenantId", "PatientId", "Kind")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_patient_consent_tenant_id_patient_id_kind");

                    b.ToTable("lab_patient_consent");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPatientMerge", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("DifferentIpnConfirmed")
                        .HasColumnType("boolean")
                        .HasColumnName("different_ipn_confirmed");

                    b.Property<DateTime>("MergedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("merged_at");

                    b.Property<string>("MergedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("merged_by_id");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("MovedJson")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("moved_json");

                    b.Property<string>("Reason")
                        .IsRequired()
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("reason");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("SourceCaption")
                        .HasMaxLength(300)
                        .HasColumnType("character varying(300)")
                        .HasColumnName("source_caption");

                    b.Property<string>("SourcePatientId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("source_patient_id");

                    b.Property<string>("TargetCaption")
                        .HasMaxLength(300)
                        .HasColumnType("character varying(300)")
                        .HasColumnName("target_caption");

                    b.Property<string>("TargetPatientId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("target_patient_id");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_patient_merge");

                    b.HasIndex("SourcePatientId")
                        .HasDatabaseName("ix_lab_patient_merge_source_patient_id");

                    b.HasIndex("TargetPatientId")
                        .HasDatabaseName("ix_lab_patient_merge_target_patient_id");

                    b.HasIndex("TenantId", "SourcePatientId")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_patient_merge_tenant_id_source_patient_id");

                    b.HasIndex("TenantId", "TargetPatientId")
                        .HasDatabaseName("ix_lab_patient_merge_tenant_id_target_patient_id");

                    b.ToTable("lab_patient_merge");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPatientNotification", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<int>("Attempts")
                        .HasColumnType("integer")
                        .HasColumnName("attempts");

                    b.Property<string>("Channel")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("channel");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("IdempotencyKey")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("idempotency_key");

                    b.Property<string>("LastError")
                        .HasMaxLength(1024)
                        .HasColumnType("character varying(1024)")
                        .HasColumnName("last_error");

                    b.Property<string>("LockedBy")
                        .HasMaxLength(96)
                        .HasColumnType("character varying(96)")
                        .HasColumnName("locked_by");

                    b.Property<DateTime?>("LockedUntil")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("locked_until");

                    b.Property<string>("MessageText")
                        .HasMaxLength(1000)
                        .HasColumnType("character varying(1000)")
                        .HasColumnName("message_text");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<DateTime?>("NextAttemptAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("next_attempt_at");

                    b.Property<string>("OrderId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_id");

                    b.Property<string>("PatientId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("patient_id");

                    b.Property<string>("Payload")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("payload");

                    b.Property<string>("ProviderMessageId")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("provider_message_id");

                    b.Property<string>("ReasonCode")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("reason_code");

                    b.Property<string>("RecipientEmployeeId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("recipient_employee_id");

                    b.Property<string>("RecipientMasked")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("recipient_masked");

                    b.Property<string>("RecipientType")
                        .IsRequired()
                        .ValueGeneratedOnAdd()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasDefaultValue("PATIENT")
                        .HasColumnName("recipient_type");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<DateTime?>("SentAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("sent_at");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("status");

                    b.Property<string>("TemplateCode")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("template_code");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<DateTime?>("UpdatedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("updated_at");

                    b.HasKey("Id")
                        .HasName("pk_lab_patient_notification");

                    b.HasIndex("RecipientEmployeeId")
                        .HasDatabaseName("ix_lab_patient_notification_recipient_employee_id");

                    b.HasIndex("TenantId", "IdempotencyKey")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_patient_notification_tenant_id_idempotency_key");

                    b.HasIndex("TenantId", "Status", "NextAttemptAt")
                        .HasDatabaseName("ix_lab_patient_notification_tenant_id_status_next_attempt_at");

                    b.ToTable("lab_patient_notification");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPayer", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("code");

                    b.Property<string>("ContactPerson")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("contact_person");

                    b.Property<DateTime?>("ContractDate")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("contract_date");

                    b.Property<string>("ContractNumber")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("contract_number");

                    b.Property<DateTime?>("ContractValidTo")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("contract_valid_to");

                    b.Property<decimal>("CoveragePct")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("coverage_pct");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("Edrpou")
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("edrpou");

                    b.Property<string>("Email")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("email");

                    b.Property<decimal>("FranchiseAmount")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("franchise_amount");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("Kind")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("kind");

                    b.Property<string>("MedicalProgramId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("medical_program_id");

                    b.Property<string>("MedlinkContractId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("medlink_contract_id");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("name");

                    b.Property<string>("OrganizationName")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("organization_name");

                    b.Property<string>("Phone")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("phone");

                    b.Property<string>("PriceListId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("price_list_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<bool>("RequiresAuthorization")
                        .HasColumnType("boolean")
                        .HasColumnName("requires_authorization");

                    b.Property<bool>("RequiresPolicy")
                        .HasColumnType("boolean")
                        .HasColumnName("requires_policy");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_payer");

                    b.HasIndex("PriceListId")
                        .HasDatabaseName("ix_lab_payer_price_list_id");

                    b.HasIndex("TenantId", "Code")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_payer_tenant_id_code");

                    b.ToTable("lab_payer");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPayment", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<decimal>("Amount")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("amount");

                    b.Property<string>("CashierId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("cashier_id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("ExportBatchId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("export_batch_id");

                    b.Property<string>("Method")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("method");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Note")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("note");

                    b.Property<string>("OrderId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_id");

                    b.Property<DateTime>("PaidAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("paid_at");

                    b.Property<string>("ReceiptNumber")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("receipt_number");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("RegisterId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("register_id");

                    b.Property<string>("ShiftId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("shift_id");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_payment");

                    b.HasIndex("OrderId")
                        .HasDatabaseName("ix_lab_payment_order_id");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_payment_tenant_id");

                    b.ToTable("lab_payment");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPerformer", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Address")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("address");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("code");

                    b.Property<DateTime?>("ContractDate")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("contract_date");

                    b.Property<string>("ContractNumber")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("contract_number");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<int>("DefaultTatHours")
                        .HasColumnType("integer")
                        .HasColumnName("default_tat_hours");

                    b.Property<Guid?>("DepartmentId")
                        .HasColumnType("uuid")
                        .HasColumnName("department_id");

                    b.Property<string>("Edrpou")
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("edrpou");

                    b.Property<string>("Email")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("email");

                    b.Property<string>("ExchangeMode")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("exchange_mode");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("Kind")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("kind");

                    b.Property<string>("LicenseNumber")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("license_number");

                    b.Property<string>("MedlinkProvider")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("medlink_provider");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("name");

                    b.Property<string>("Phone")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("phone");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("ReportNote")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("report_note");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_performer");

                    b.HasIndex("DepartmentId")
                        .HasDatabaseName("ix_lab_performer_department_id");

                    b.HasIndex("TenantId", "Code")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_performer_tenant_id_code");

                    b.ToTable("lab_performer");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPerformerEvaluation", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("Decision")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("decision");

                    b.Property<DateTime>("EvaluatedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("evaluated_at");

                    b.Property<string>("EvaluatedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("evaluated_by_id");

                    b.Property<string>("MetricsJson")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("metrics_json");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<DateTime?>("NextReviewAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("next_review_at");

                    b.Property<string>("Note")
                        .HasMaxLength(1024)
                        .HasColumnType("character varying(1024)")
                        .HasColumnName("note");

                    b.Property<string>("PerformerId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("performer_id");

                    b.Property<int>("PriceScore")
                        .HasColumnType("integer")
                        .HasColumnName("price_score");

                    b.Property<int>("QualityScore")
                        .HasColumnType("integer")
                        .HasColumnName("quality_score");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<int>("ServiceScore")
                        .HasColumnType("integer")
                        .HasColumnName("service_score");

                    b.Property<int>("TatScore")
                        .HasColumnType("integer")
                        .HasColumnName("tat_score");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<decimal>("TotalScore")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("total_score");

                    b.Property<int>("Year")
                        .HasColumnType("integer")
                        .HasColumnName("year");

                    b.HasKey("Id")
                        .HasName("pk_lab_performer_evaluation");

                    b.HasIndex("PerformerId")
                        .HasDatabaseName("ix_lab_performer_evaluation_performer_id");

                    b.HasIndex("TenantId", "PerformerId")
                        .HasDatabaseName("ix_lab_performer_evaluation_tenant_id_performer_id");

                    b.HasIndex("TenantId", "PerformerId", "Year")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_performer_evaluation_tenant_id_performer_id_year");

                    b.ToTable("lab_performer_evaluation");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPerformerInvoice", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<decimal>("Amount")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("amount");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<decimal>("Difference")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("difference");

                    b.Property<decimal>("ExpectedAmount")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("expected_amount");

                    b.Property<DateTime>("InvoiceDate")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("invoice_date");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Note")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("note");

                    b.Property<string>("Number")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("number");

                    b.Property<decimal>("PaidAmount")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("paid_amount");

                    b.Property<DateTime?>("PaidAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("paid_at");

                    b.Property<string>("PaymentRef")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("payment_ref");

                    b.Property<string>("PerformerId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("performer_id");

                    b.Property<DateTime?>("PeriodFrom")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("period_from");

                    b.Property<DateTime?>("PeriodTo")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("period_to");

                    b.Property<DateTime?>("ReconciledAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("reconciled_at");

                    b.Property<string>("ReconciledById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("reconciled_by_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("ResolveReason")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("resolve_reason");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("status");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_performer_invoice");

                    b.HasIndex("PerformerId")
                        .HasDatabaseName("ix_lab_performer_invoice_performer_id");

                    b.HasIndex("TenantId", "PerformerId")
                        .HasDatabaseName("ix_lab_performer_invoice_tenant_id_performer_id");

                    b.HasIndex("TenantId", "PerformerId", "Number")
                        .HasDatabaseName("ix_lab_performer_invoice_tenant_id_performer_id_number");

                    b.ToTable("lab_performer_invoice");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPerformerInvoiceLine", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<decimal>("Amount")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("amount");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("Description")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("description");

                    b.Property<decimal>("ExpectedAmount")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("expected_amount");

                    b.Property<string>("ExternalCode")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("external_code");

                    b.Property<string>("ExternalOrderNumber")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("external_order_number");

                    b.Property<string>("InvoiceId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("invoice_id");

                    b.Property<string>("MatchStatus")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("match_status");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("SendOutItemId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("send_out_item_id");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_performer_invoice_line");

                    b.HasIndex("InvoiceId")
                        .HasDatabaseName("ix_lab_performer_invoice_line_invoice_id");

                    b.HasIndex("SendOutItemId")
                        .HasDatabaseName("ix_lab_performer_invoice_line_send_out_item_id");

                    b.HasIndex("TenantId", "InvoiceId")
                        .HasDatabaseName("ix_lab_performer_invoice_line_tenant_id_invoice_id");

                    b.HasIndex("TenantId", "SendOutItemId")
                        .HasDatabaseName("ix_lab_performer_invoice_line_tenant_id_send_out_item_id");

                    b.ToTable("lab_performer_invoice_line");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPerformerTest", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<decimal?>("Cost")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("cost");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("ExternalCode")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("external_code");

                    b.Property<string>("ExternalName")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("external_name");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<bool>("IsDefaultRoute")
                        .HasColumnType("boolean")
                        .HasColumnName("is_default_route");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("PerformerId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("performer_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("SpecimenRequirements")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("specimen_requirements");

                    b.Property<int?>("TatHours")
                        .HasColumnType("integer")
                        .HasColumnName("tat_hours");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("TestId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("test_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_performer_test");

                    b.HasIndex("PerformerId")
                        .HasDatabaseName("ix_lab_performer_test_performer_id");

                    b.HasIndex("TestId")
                        .HasDatabaseName("ix_lab_performer_test_test_id");

                    b.HasIndex("TenantId", "PerformerId", "TestId")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_performer_test_tenant_id_performer_id_test_id");

                    b.ToTable("lab_performer_test");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPreauth", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<decimal>("ApprovedAmount")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("approved_amount");

                    b.Property<string>("AuthorizationNumber")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("authorization_number");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<DateTime?>("DecidedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("decided_at");

                    b.Property<string>("DecidedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("decided_by_id");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Note")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("note");

                    b.Property<string>("Number")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("number");

                    b.Property<string>("OrderId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_id");

                    b.Property<string>("PatientId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("patient_id");

                    b.Property<Guid?>("PatientInsuranceId")
                        .HasColumnType("uuid")
                        .HasColumnName("patient_insurance_id");

                    b.Property<string>("PayerId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("payer_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("RejectReason")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("reject_reason");

                    b.Property<decimal>("RequestedAmount")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("requested_amount");

                    b.Property<DateTime>("RequestedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("requested_at");

                    b.Property<string>("RequestedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("requested_by_id");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("status");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<DateTime?>("ValidTo")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("valid_to");

                    b.HasKey("Id")
                        .HasName("pk_lab_preauth");

                    b.HasIndex("PatientId")
                        .HasDatabaseName("ix_lab_preauth_patient_id");

                    b.HasIndex("PatientInsuranceId")
                        .HasDatabaseName("ix_lab_preauth_patient_insurance_id");

                    b.HasIndex("PayerId")
                        .HasDatabaseName("ix_lab_preauth_payer_id");

                    b.HasIndex("TenantId", "Number")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_preauth_tenant_id_number");

                    b.HasIndex("TenantId", "PatientId")
                        .HasDatabaseName("ix_lab_preauth_tenant_id_patient_id");

                    b.HasIndex("TenantId", "PatientInsuranceId")
                        .HasDatabaseName("ix_lab_preauth_tenant_id_patient_insurance_id");

                    b.HasIndex("TenantId", "PayerId")
                        .HasDatabaseName("ix_lab_preauth_tenant_id_payer_id");

                    b.HasIndex("TenantId", "PayerId", "Status")
                        .HasDatabaseName("ix_lab_preauth_tenant_id_payer_id_status");

                    b.ToTable("lab_preauth");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPreauthItem", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<decimal>("Amount")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("amount");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("IsApproved")
                        .HasColumnType("boolean")
                        .HasColumnName("is_approved");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("name");

                    b.Property<string>("PreauthId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("preauth_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("TestId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("test_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_preauth_item");

                    b.HasIndex("PreauthId")
                        .HasDatabaseName("ix_lab_preauth_item_preauth_id");

                    b.HasIndex("TenantId", "PreauthId")
                        .HasDatabaseName("ix_lab_preauth_item_tenant_id_preauth_id");

                    b.ToTable("lab_preauth_item");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPriceList", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("Currency")
                        .IsRequired()
                        .HasMaxLength(3)
                        .HasColumnType("character varying(3)")
                        .HasColumnName("currency");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<bool>("IsDefault")
                        .HasColumnType("boolean")
                        .HasColumnName("is_default");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("name");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<DateTime?>("ValidFrom")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("valid_from");

                    b.Property<DateTime?>("ValidTo")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("valid_to");

                    b.HasKey("Id")
                        .HasName("pk_lab_price_list");

                    b.HasIndex("TenantId", "Code")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_price_list_tenant_id_code");

                    b.ToTable("lab_price_list");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPriceListItem", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<decimal>("Price")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("price");

                    b.Property<string>("PriceListId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("price_list_id");

                    b.Property<string>("ProfileId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("profile_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("TestId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("test_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_price_list_item");

                    b.HasIndex("PriceListId")
                        .HasDatabaseName("ix_lab_price_list_item_price_list_id");

                    b.HasIndex("TenantId", "PriceListId", "ProfileId", "TestId")
                        .HasDatabaseName("ix_lab_price_list_item_tenant_id_price_list_id_profile_id_test_id");

                    b.ToTable("lab_price_list_item");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPricePackage", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("MemberIdsJson")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("member_ids_json");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("name");

                    b.Property<decimal>("Price")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("price");

                    b.Property<string>("PriceListId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("price_list_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_price_package");

                    b.HasIndex("PriceListId")
                        .HasDatabaseName("ix_lab_price_package_price_list_id");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_price_package_tenant_id");

                    b.ToTable("lab_price_package");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabQcMaterial", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("AnalyzerId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("analyzer_id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<DateTime>("ExpiryDate")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("expiry_date");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("Level")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("level");

                    b.Property<string>("LotNumber")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("lot_number");

                    b.Property<string>("Manufacturer")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("manufacturer");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("name");

                    b.Property<int>("OpenStabilityDays")
                        .HasColumnType("integer")
                        .HasColumnName("open_stability_days");

                    b.Property<DateTime?>("OpenedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("opened_at");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_qc_material");

                    b.HasIndex("AnalyzerId")
                        .HasDatabaseName("ix_lab_qc_material_analyzer_id");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_qc_material_tenant_id");

                    b.ToTable("lab_qc_material");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabQcResult", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("AnalyzerId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("analyzer_id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("IsRejection")
                        .HasColumnType("boolean")
                        .HasColumnName("is_rejection");

                    b.Property<bool>("IsWarning")
                        .HasColumnType("boolean")
                        .HasColumnName("is_warning");

                    b.Property<bool>("LockoutEnforced")
                        .HasColumnType("boolean")
                        .HasColumnName("lockout_enforced");

                    b.Property<string>("LockoutId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("lockout_id");

                    b.Property<double>("MeasuredValue")
                        .HasColumnType("double precision")
                        .HasColumnName("measured_value");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("OperatorId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("operator_id");

                    b.Property<string>("QcMaterialId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("qc_material_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("ResolutionAction")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("resolution_action");

                    b.Property<DateTime?>("ResolvedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("resolved_at");

                    b.Property<string>("ResolvedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("resolved_by_id");

                    b.Property<DateTime>("RunAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("run_at");

                    b.Property<double>("TargetMean")
                        .HasColumnType("double precision")
                        .HasColumnName("target_mean");

                    b.Property<double>("TargetSd")
                        .HasColumnType("double precision")
                        .HasColumnName("target_sd");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("TestCode")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("test_code");

                    b.Property<string>("ViolatedRulesJson")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("violated_rules_json");

                    b.Property<double>("ZScore")
                        .HasColumnType("double precision")
                        .HasColumnName("z_score");

                    b.HasKey("Id")
                        .HasName("pk_lab_qc_result");

                    b.HasIndex("QcMaterialId")
                        .HasDatabaseName("ix_lab_qc_result_qc_material_id");

                    b.HasIndex("TenantId", "QcMaterialId", "TestCode", "RunAt")
                        .HasDatabaseName("ix_lab_qc_result_tenant_id_qc_material_id_test_code_run_at");

                    b.ToTable("lab_qc_result");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabQcTarget", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("QcMaterialId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("qc_material_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<double>("TargetMean")
                        .HasColumnType("double precision")
                        .HasColumnName("target_mean");

                    b.Property<double>("TargetSd")
                        .HasColumnType("double precision")
                        .HasColumnName("target_sd");

                    b.Property<double?>("TeaPct")
                        .HasColumnType("double precision")
                        .HasColumnName("tea_pct");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("TestCode")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("test_code");

                    b.Property<string>("Unit")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("unit");

                    b.HasKey("Id")
                        .HasName("pk_lab_qc_target");

                    b.HasIndex("QcMaterialId")
                        .HasDatabaseName("ix_lab_qc_target_qc_material_id");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_qc_target_tenant_id");

                    b.ToTable("lab_qc_target");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabQueueRoom", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("name");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("ServiceCodes")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("service_codes");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_queue_room");

                    b.HasIndex("TenantId", "Code")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_queue_room_tenant_id_code");

                    b.ToTable("lab_queue_room");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabQueueService", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(8)
                        .HasColumnType("character varying(8)")
                        .HasColumnName("code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("Kind")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("kind");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("name");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<int>("SlaMinutes")
                        .HasColumnType("integer")
                        .HasColumnName("sla_minutes");

                    b.Property<int>("SortOrder")
                        .HasColumnType("integer")
                        .HasColumnName("sort_order");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_queue_service");

                    b.HasIndex("TenantId", "Code")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_queue_service_tenant_id_code");

                    b.ToTable("lab_queue_service");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabQueueTicket", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("AccessCode")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("access_code");

                    b.Property<DateTime?>("AppointmentAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("appointment_at");

                    b.Property<int>("CallCount")
                        .HasColumnType("integer")
                        .HasColumnName("call_count");

                    b.Property<DateTime?>("CalledAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("called_at");

                    b.Property<string>("CalledById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("called_by_id");

                    b.Property<string>("CheckInCode")
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("check_in_code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<DateTime?>("DoneAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("done_at");

                    b.Property<DateTime>("IssuedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("issued_at");

                    b.Property<string>("IssuedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("issued_by_id");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<DateTime?>("NoShowAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("no_show_at");

                    b.Property<string>("Note")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("note");

                    b.Property<string>("Number")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("number");

                    b.Property<string>("OrderId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_id");

                    b.Property<string>("PatientId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("patient_id");

                    b.Property<string>("Priority")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("priority");

                    b.Property<string>("QueueDay")
                        .IsRequired()
                        .HasMaxLength(10)
                        .HasColumnType("character varying(10)")
                        .HasColumnName("queue_day");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("RoomId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("room_id");

                    b.Property<string>("RoomName")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("room_name");

                    b.Property<int>("Seq")
                        .HasColumnType("integer")
                        .HasColumnName("seq");

                    b.Property<string>("ServiceCode")
                        .IsRequired()
                        .HasMaxLength(8)
                        .HasColumnType("character varying(8)")
                        .HasColumnName("service_code");

                    b.Property<string>("ServiceId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("service_id");

                    b.Property<DateTime?>("ServingAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("serving_at");

                    b.Property<string>("Source")
                        .IsRequired()
                        .HasMaxLength(8)
                        .HasColumnType("character varying(8)")
                        .HasColumnName("source");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("status");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<DateTime?>("WaitingSince")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("waiting_since");

                    b.HasKey("Id")
                        .HasName("pk_lab_queue_ticket");

                    b.HasIndex("AccessCode")
                        .HasDatabaseName("ix_lab_queue_ticket_access_code");

                    b.HasIndex("PatientId")
                        .HasDatabaseName("ix_lab_queue_ticket_patient_id");

                    b.HasIndex("TenantId", "PatientId")
                        .HasDatabaseName("ix_lab_queue_ticket_tenant_id_patient_id");

                    b.HasIndex("TenantId", "QueueDay", "Status")
                        .HasDatabaseName("ix_lab_queue_ticket_tenant_id_queue_day_status");

                    b.HasIndex("TenantId", "QueueDay", "ServiceCode", "Seq")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_queue_ticket_tenant_id_queue_day_service_code_seq");

                    b.ToTable("lab_queue_ticket");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabReagentConsumption", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("ActorId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("actor_id");

                    b.Property<string>("AnalyzerId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("analyzer_id");

                    b.Property<DateTime>("At")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("at");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("Kind")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("kind");

                    b.Property<string>("LotId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("lot_id");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("OrderTestId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_test_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("ResultId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("result_id");

                    b.Property<string>("SampleId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("sample_id");

                    b.Property<int>("Shortfall")
                        .HasColumnType("integer")
                        .HasColumnName("shortfall");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("TestCode")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("test_code");

                    b.Property<int>("Units")
                        .HasColumnType("integer")
                        .HasColumnName("units");

                    b.Property<string>("Warning")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("warning");

                    b.HasKey("Id")
                        .HasName("pk_lab_reagent_consumption");

                    b.HasIndex("LotId")
                        .HasDatabaseName("ix_lab_reagent_consumption_lot_id");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_reagent_consumption_tenant_id");

                    b.ToTable("lab_reagent_consumption");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabReagentItem", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CatalogNumber")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("catalog_number");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("Manufacturer")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("manufacturer");

                    b.Property<int>("MinimumTests")
                        .HasColumnType("integer")
                        .HasColumnName("minimum_tests");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("name");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("Storage")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("storage");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("TestCode")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("test_code");

                    b.Property<string>("Unit")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("unit");

                    b.HasKey("Id")
                        .HasName("pk_lab_reagent_item");

                    b.HasIndex("TenantId", "Code")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_reagent_item_tenant_id_code");

                    b.ToTable("lab_reagent_item");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabReagentLot", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("AnalyzerId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("analyzer_id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<DateTime>("ExpiryDate")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("expiry_date");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("LotNumber")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("lot_number");

                    b.Property<string>("Manufacturer")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("manufacturer");

                    b.Property<int>("MinimumTests")
                        .HasColumnType("integer")
                        .HasColumnName("minimum_tests");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<int?>("OnboardStabilityDays")
                        .HasColumnType("integer")
                        .HasColumnName("onboard_stability_days");

                    b.Property<DateTime?>("OpenedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("opened_at");

                    b.Property<string>("ReagentItemId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("reagent_item_id");

                    b.Property<string>("ReagentName")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("reagent_name");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("TestCode")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("test_code");

                    b.Property<int>("TestsInitial")
                        .HasColumnType("integer")
                        .HasColumnName("tests_initial");

                    b.Property<int>("TestsRemaining")
                        .HasColumnType("integer")
                        .HasColumnName("tests_remaining");

                    b.Property<int>("UnitsPerTest")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("integer")
                        .HasDefaultValue(1)
                        .HasColumnName("units_per_test");

                    b.HasKey("Id")
                        .HasName("pk_lab_reagent_lot");

                    b.HasIndex("AnalyzerId")
                        .HasDatabaseName("ix_lab_reagent_lot_analyzer_id");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_reagent_lot_tenant_id");

                    b.ToTable("lab_reagent_lot");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabReferenceLayer", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<double>("AgeFrom")
                        .HasColumnType("double precision")
                        .HasColumnName("age_from");

                    b.Property<int?>("AgeGroupId")
                        .HasColumnType("integer")
                        .HasColumnName("age_group_id");

                    b.Property<double>("AgeTo")
                        .HasColumnType("double precision")
                        .HasColumnName("age_to");

                    b.Property<string>("AgeUnit")
                        .IsRequired()
                        .HasMaxLength(8)
                        .HasColumnType("character varying(8)")
                        .HasColumnName("age_unit");

                    b.Property<string>("AnalyzerCode")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("analyzer_code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<double?>("CritHigh")
                        .HasColumnType("double precision")
                        .HasColumnName("crit_high");

                    b.Property<double?>("CritLow")
                        .HasColumnType("double precision")
                        .HasColumnName("crit_low");

                    b.Property<double?>("DeltaCheckMaxPct")
                        .HasColumnType("double precision")
                        .HasColumnName("delta_check_max_pct");

                    b.Property<double?>("Dilution")
                        .HasColumnType("double precision")
                        .HasColumnName("dilution");

                    b.Property<string>("Gender")
                        .IsRequired()
                        .HasMaxLength(8)
                        .HasColumnType("character varying(8)")
                        .HasColumnName("gender");

                    b.Property<string>("Icd10Code")
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("icd10_code");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<bool>("IsAge")
                        .HasColumnType("boolean")
                        .HasColumnName("is_age");

                    b.Property<bool>("IsGender")
                        .HasColumnType("boolean")
                        .HasColumnName("is_gender");

                    b.Property<bool>("IsMenstrualPhase")
                        .HasColumnType("boolean")
                        .HasColumnName("is_menstrual_phase");

                    b.Property<bool>("IsPregnancy")
                        .HasColumnType("boolean")
                        .HasColumnName("is_pregnancy");

                    b.Property<string>("LayerType")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("layer_type");

                    b.Property<string>("MenstrualPhase")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("menstrual_phase");

                    b.Property<string>("MethodCode")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("method_code");

                    b.Property<string>("MethodName")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("method_name");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<double?>("NormHigh")
                        .HasColumnType("double precision")
                        .HasColumnName("norm_high");

                    b.Property<double?>("NormLow")
                        .HasColumnType("double precision")
                        .HasColumnName("norm_low");

                    b.Property<string>("NormName")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("norm_name");

                    b.Property<string>("NormText")
                        .HasColumnType("text")
                        .HasColumnName("norm_text");

                    b.Property<int?>("PregnancyWeekFrom")
                        .HasColumnType("integer")
                        .HasColumnName("pregnancy_week_from");

                    b.Property<int?>("PregnancyWeekTo")
                        .HasColumnType("integer")
                        .HasColumnName("pregnancy_week_to");

                    b.Property<int>("PriorityOrder")
                        .HasColumnType("integer")
                        .HasColumnName("priority_order");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("Source")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("source");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("TestCode")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("test_code");

                    b.Property<string>("TestId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("test_id");

                    b.Property<string>("Unit")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("unit");

                    b.Property<int?>("UnitId")
                        .HasColumnType("integer")
                        .HasColumnName("unit_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_reference_layer");

                    b.HasIndex("TenantId", "TestCode", "MethodCode", "PriorityOrder")
                        .HasDatabaseName("ix_lab_reference_layer_tenant_id_test_code_method_code_priority_order");

                    b.ToTable("lab_reference_layer");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabReflexRule", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<bool>("AutoApprove")
                        .HasColumnType("boolean")
                        .HasColumnName("auto_approve");

                    b.Property<string>("ConditionOperator")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("condition_operator");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("Description")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("description");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("ReflexTestCode")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("reflex_test_code");

                    b.Property<bool>("RequiresSameSample")
                        .HasColumnType("boolean")
                        .HasColumnName("requires_same_sample");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<double?>("ThresholdValue")
                        .HasColumnType("double precision")
                        .HasColumnName("threshold_value");

                    b.Property<string>("TriggerTestCode")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("trigger_test_code");

                    b.HasKey("Id")
                        .HasName("pk_lab_reflex_rule");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_reflex_rule_tenant_id");

                    b.ToTable("lab_reflex_rule");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabRejectionReason", b =>
                {
                    b.Property<int>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("integer")
                        .HasColumnName("id");

                    NpgsqlPropertyBuilderExtensions.UseIdentityByDefaultColumn(b.Property<int>("Id"));

                    b.Property<string>("Category")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("category");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("name");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<bool>("RequiresRecollection")
                        .HasColumnType("boolean")
                        .HasColumnName("requires_recollection");

                    b.Property<int>("SortOrder")
                        .HasColumnType("integer")
                        .HasColumnName("sort_order");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_rejection_reason");

                    b.HasIndex("TenantId", "Code")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_rejection_reason_tenant_id_code");

                    b.ToTable("lab_rejection_reason");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabReportArchive", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("AmendReason")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("amend_reason");

                    b.Property<int?>("AmendsVersionNo")
                        .HasColumnType("integer")
                        .HasColumnName("amends_version_no");

                    b.Property<string>("ContentHash")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("content_hash");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<int>("DuplicatesPrinted")
                        .HasColumnType("integer")
                        .HasColumnName("duplicates_printed");

                    b.Property<string>("Html")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("html");

                    b.Property<string>("IssuedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("issued_by_id");

                    b.Property<string>("Kind")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("kind");

                    b.Property<string>("Language")
                        .IsRequired()
                        .HasMaxLength(8)
                        .HasColumnType("character varying(8)")
                        .HasColumnName("language");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("OrderId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_id");

                    b.Property<byte[]>("Pdf")
                        .HasColumnType("bytea")
                        .HasColumnName("pdf");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("Variant")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("variant");

                    b.Property<int>("VersionNo")
                        .HasColumnType("integer")
                        .HasColumnName("version_no");

                    b.HasKey("Id")
                        .HasName("pk_lab_report_archive");

                    b.HasIndex("OrderId")
                        .HasDatabaseName("ix_lab_report_archive_order_id");

                    b.HasIndex("TenantId", "OrderId", "VersionNo")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_report_archive_tenant_id_order_id_version_no");

                    b.ToTable("lab_report_archive");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabReportConclusion", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("IndicatorCodes")
                        .HasMaxLength(1024)
                        .HasColumnType("character varying(1024)")
                        .HasColumnName("indicator_codes");

                    b.Property<string>("InterpreterEmployeeId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("interpreter_employee_id");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("OrderId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_id");

                    b.Property<string>("PerformerEmployeeId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("performer_employee_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("Source")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("source");

                    b.Property<string>("TemplateId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("template_id");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("Text")
                        .HasMaxLength(4000)
                        .HasColumnType("character varying(4000)")
                        .HasColumnName("text");

                    b.HasKey("Id")
                        .HasName("pk_lab_report_conclusion");

                    b.HasIndex("InterpreterEmployeeId")
                        .HasDatabaseName("ix_lab_report_conclusion_interpreter_employee_id");

                    b.HasIndex("OrderId")
                        .HasDatabaseName("ix_lab_report_conclusion_order_id");

                    b.HasIndex("PerformerEmployeeId")
                        .HasDatabaseName("ix_lab_report_conclusion_performer_employee_id");

                    b.HasIndex("TenantId", "InterpreterEmployeeId")
                        .HasDatabaseName("ix_lab_report_conclusion_tenant_id_interpreter_employee_id");

                    b.HasIndex("TenantId", "OrderId")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_report_conclusion_tenant_id_order_id");

                    b.HasIndex("TenantId", "PerformerEmployeeId")
                        .HasDatabaseName("ix_lab_report_conclusion_tenant_id_performer_employee_id");

                    b.ToTable("lab_report_conclusion");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabReportRun", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("Format")
                        .IsRequired()
                        .HasMaxLength(8)
                        .HasColumnType("character varying(8)")
                        .HasColumnName("format");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("ParamsJson")
                        .HasColumnType("text")
                        .HasColumnName("params_json");

                    b.Property<string>("PatientId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("patient_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("ReportType")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("report_type");

                    b.Property<int>("Rows")
                        .HasColumnType("integer")
                        .HasColumnName("rows");

                    b.Property<DateTime>("RunAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("run_at");

                    b.Property<string>("RunBy")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("run_by");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_report_run");

                    b.HasIndex("PatientId")
                        .HasDatabaseName("ix_lab_report_run_patient_id");

                    b.HasIndex("TenantId", "RunAt")
                        .HasDatabaseName("ix_lab_report_run_tenant_id_run_at");

                    b.ToTable("lab_report_run");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabReportTemplate", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("FooterText")
                        .HasColumnType("text")
                        .HasColumnName("footer_text");

                    b.Property<string>("HeaderNote")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("header_note");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("Languages")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("languages");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("name");

                    b.Property<string>("Note")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("note");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("Title")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("title");

                    b.Property<string>("Variant")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("variant");

                    b.Property<int>("Version")
                        .HasColumnType("integer")
                        .HasColumnName("version");

                    b.HasKey("Id")
                        .HasName("pk_lab_report_template");

                    b.HasIndex("TenantId", "Variant", "Version")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_report_template_tenant_id_variant_version");

                    b.ToTable("lab_report_template");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabResultAttempt", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<DateTime?>("AcceptedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("accepted_at");

                    b.Property<string>("AcceptedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("accepted_by_id");

                    b.Property<string>("AnalyzerId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("analyzer_id");

                    b.Property<int>("AttemptNo")
                        .HasColumnType("integer")
                        .HasColumnName("attempt_no");

                    b.Property<string>("Comment")
                        .HasMaxLength(1024)
                        .HasColumnType("character varying(1024)")
                        .HasColumnName("comment");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<double?>("DilutionFactor")
                        .HasColumnType("double precision")
                        .HasColumnName("dilution_factor");

                    b.Property<DateTime>("EnteredAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("entered_at");

                    b.Property<string>("EnteredById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("entered_by_id");

                    b.Property<string>("Flag")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("flag");

                    b.Property<bool>("IsAccepted")
                        .HasColumnType("boolean")
                        .HasColumnName("is_accepted");

                    b.Property<string>("Kind")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("kind");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<double?>("NumericValue")
                        .HasColumnType("double precision")
                        .HasColumnName("numeric_value");

                    b.Property<string>("OrderTestId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_test_id");

                    b.Property<bool>("OutOfLinearity")
                        .HasColumnType("boolean")
                        .HasColumnName("out_of_linearity");

                    b.Property<double?>("RawValue")
                        .HasColumnType("double precision")
                        .HasColumnName("raw_value");

                    b.Property<string>("ReagentLotId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("reagent_lot_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("StringValue")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("string_value");

                    b.Property<bool>("SupersededByRerun")
                        .HasColumnType("boolean")
                        .HasColumnName("superseded_by_rerun");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("Unit")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("unit");

                    b.HasKey("Id")
                        .HasName("pk_lab_result_attempt");

                    b.HasIndex("OrderTestId")
                        .HasDatabaseName("ix_lab_result_attempt_order_test_id");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_result_attempt_tenant_id");

                    b.ToTable("lab_result_attempt");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabResultHistory", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Action")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("action");

                    b.Property<string>("ActorId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("actor_id");

                    b.Property<DateTime>("At")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("at");

                    b.Property<string>("Comment")
                        .HasMaxLength(1024)
                        .HasColumnType("character varying(1024)")
                        .HasColumnName("comment");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("Flag")
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("flag");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<double?>("NumericValue")
                        .HasColumnType("double precision")
                        .HasColumnName("numeric_value");

                    b.Property<string>("OrderTestId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_test_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("ResultId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("result_id");

                    b.Property<string>("SnapshotJson")
                        .HasColumnType("text")
                        .HasColumnName("snapshot_json");

                    b.Property<string>("StringValue")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("string_value");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<int>("Version")
                        .HasColumnType("integer")
                        .HasColumnName("version");

                    b.HasKey("Id")
                        .HasName("pk_lab_result_history");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_result_history_tenant_id");

                    b.ToTable("lab_result_history");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabRoutingLog", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("ActorId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("actor_id");

                    b.Property<string>("AnalyzerId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("analyzer_id");

                    b.Property<DateTime>("At")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("at");

                    b.Property<string>("CandidatesJson")
                        .HasColumnType("text")
                        .HasColumnName("candidates_json");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("Event")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("event");

                    b.Property<string>("FromAnalyzerId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("from_analyzer_id");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("OrderId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_id");

                    b.Property<string>("OrderTestId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_test_id");

                    b.Property<string>("Reason")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("reason");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("RoutedBy")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("routed_by");

                    b.Property<string>("Rule")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("rule");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("TestCode")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("test_code");

                    b.HasKey("Id")
                        .HasName("pk_lab_routing_log");

                    b.HasIndex("TenantId", "At")
                        .HasDatabaseName("ix_lab_routing_log_tenant_id_at");

                    b.HasIndex("TenantId", "OrderTestId")
                        .HasDatabaseName("ix_lab_routing_log_tenant_id_order_test_id");

                    b.ToTable("lab_routing_log");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabSampleLogistics", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CourierName")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("courier_name");

                    b.Property<string>("CourierPhone")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("courier_phone");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<Guid>("DestinationDepartmentId")
                        .HasColumnType("uuid")
                        .HasColumnName("destination_department_id");

                    b.Property<DateTime?>("DispatchedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("dispatched_at");

                    b.Property<string>("DispatchedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("dispatched_by_id");

                    b.Property<bool>("IsColdChainViolated")
                        .HasColumnType("boolean")
                        .HasColumnName("is_cold_chain_violated");

                    b.Property<string>("ManifestNumber")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("manifest_number");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Notes")
                        .HasColumnType("text")
                        .HasColumnName("notes");

                    b.Property<Guid>("OriginDepartmentId")
                        .HasColumnType("uuid")
                        .HasColumnName("origin_department_id");

                    b.Property<DateTime?>("ReceivedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("received_at");

                    b.Property<string>("ReceivedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("received_by_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("RouteId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("route_id");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("status");

                    b.Property<double?>("TemperatureDispatch")
                        .HasColumnType("double precision")
                        .HasColumnName("temperature_dispatch");

                    b.Property<double?>("TemperatureReceipt")
                        .HasColumnType("double precision")
                        .HasColumnName("temperature_receipt");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_sample_logistics");

                    b.HasIndex("DestinationDepartmentId")
                        .HasDatabaseName("ix_lab_sample_logistics_destination_department_id");

                    b.HasIndex("OriginDepartmentId")
                        .HasDatabaseName("ix_lab_sample_logistics_origin_department_id");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_sample_logistics_tenant_id");

                    b.ToTable("lab_sample_logistics");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabSampleLogisticsItem", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Barcode")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("barcode");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("LogisticsId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("logistics_id");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("SampleId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("sample_id");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("status");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_sample_logistics_item");

                    b.HasIndex("LogisticsId")
                        .HasDatabaseName("ix_lab_sample_logistics_item_logistics_id");

                    b.HasIndex("SampleId")
                        .HasDatabaseName("ix_lab_sample_logistics_item_sample_id");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_sample_logistics_item_tenant_id");

                    b.ToTable("lab_sample_logistics_item");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabSampleStageEvent", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<DateTime>("At")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("at");

                    b.Property<string>("ById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("by_id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("DataJson")
                        .HasColumnType("text")
                        .HasColumnName("data_json");

                    b.Property<string>("InstrumentId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("instrument_id");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Note")
                        .HasMaxLength(1024)
                        .HasColumnType("character varying(1024)")
                        .HasColumnName("note");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("SampleId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("sample_id");

                    b.Property<string>("StageCode")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("stage_code");

                    b.Property<double?>("Temperature")
                        .HasColumnType("double precision")
                        .HasColumnName("temperature");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_sample_stage_event");

                    b.HasIndex("SampleId")
                        .HasDatabaseName("ix_lab_sample_stage_event_sample_id");

                    b.HasIndex("TenantId", "SampleId", "At")
                        .HasDatabaseName("ix_lab_sample_stage_event_tenant_id_sample_id_at");

                    b.ToTable("lab_sample_stage_event");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabSection", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<bool>("AutoReleaseVerified")
                        .HasColumnType("boolean")
                        .HasColumnName("auto_release_verified");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<Guid?>("DepartmentId")
                        .HasColumnType("uuid")
                        .HasColumnName("department_id");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("JournalMask")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("journal_mask");

                    b.Property<string>("JournalResetPeriod")
                        .IsRequired()
                        .HasMaxLength(8)
                        .HasColumnType("character varying(8)")
                        .HasColumnName("journal_reset_period");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("name");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("SecondaryMask")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("secondary_mask");

                    b.Property<string>("SectionType")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("section_type");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("WorkflowTemplateCode")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("workflow_template_code");

                    b.HasKey("Id")
                        .HasName("pk_lab_section");

                    b.HasIndex("DepartmentId")
                        .HasDatabaseName("ix_lab_section_department_id");

                    b.HasIndex("TenantId", "Code")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_section_tenant_id_code");

                    b.ToTable("lab_section");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabSectionJournalEntry", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<int>("DayNumber")
                        .HasColumnType("integer")
                        .HasColumnName("day_number");

                    b.Property<string>("JournalNumber")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("journal_number");

                    b.Property<string>("LabSectionId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("lab_section_id");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("OrderId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_id");

                    b.Property<string>("OrderTestIdsJson")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("order_test_ids_json");

                    b.Property<string>("PeriodKey")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("period_key");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<DateTime>("RegisteredAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("registered_at");

                    b.Property<string>("RegisteredById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("registered_by_id");

                    b.Property<string>("SampleId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("sample_id");

                    b.Property<string>("SecondaryNumber")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("secondary_number");

                    b.Property<long>("SequenceValue")
                        .HasColumnType("bigint")
                        .HasColumnName("sequence_value");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("status");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_section_journal_entry");

                    b.HasIndex("LabSectionId")
                        .HasDatabaseName("ix_lab_section_journal_entry_lab_section_id");

                    b.HasIndex("OrderId")
                        .HasDatabaseName("ix_lab_section_journal_entry_order_id");

                    b.HasIndex("SampleId")
                        .HasDatabaseName("ix_lab_section_journal_entry_sample_id");

                    b.HasIndex("TenantId", "LabSectionId", "RegisteredAt")
                        .HasDatabaseName("ix_lab_section_journal_entry_tenant_id_lab_section_id_registered_at");

                    b.HasIndex("TenantId", "OrderId", "LabSectionId", "SampleId")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_section_journal_entry_tenant_id_order_id_lab_section_id_sample_id");

                    b.ToTable("lab_section_journal_entry");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabSeedMarker", b =>
                {
                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<Guid>("Code")
                        .HasColumnType("uuid")
                        .HasColumnName("code");

                    b.Property<DateTime>("AppliedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("applied_on");

                    b.Property<string>("Note")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("note");

                    b.HasKey("TenantId", "Code")
                        .HasName("pk_lab_seed_marker");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_seed_marker_tenant_id");

                    b.ToTable("lab_seed_marker");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabSendOut", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<DateTime?>("AcceptedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("accepted_at");

                    b.Property<DateTime?>("CompletedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("completed_at");

                    b.Property<string>("CourierName")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("courier_name");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<DateTime?>("DispatchedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("dispatched_at");

                    b.Property<string>("DispatchedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("dispatched_by_id");

                    b.Property<string>("ExternalBatchNumber")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("external_batch_number");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Notes")
                        .HasColumnType("text")
                        .HasColumnName("notes");

                    b.Property<string>("Number")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("number");

                    b.Property<string>("PerformerId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("performer_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("status");

                    b.Property<double?>("TemperatureDispatch")
                        .HasColumnType("double precision")
                        .HasColumnName("temperature_dispatch");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_send_out");

                    b.HasIndex("PerformerId")
                        .HasDatabaseName("ix_lab_send_out_performer_id");

                    b.HasIndex("TenantId", "Number")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_send_out_tenant_id_number");

                    b.ToTable("lab_send_out");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabSendOutItem", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<DateTime?>("DueAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("due_at");

                    b.Property<string>("ExternalCode")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("external_code");

                    b.Property<string>("ExternalOrderNumber")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("external_order_number");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("OrderTestId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_test_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("RejectReason")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("reject_reason");

                    b.Property<DateTime?>("ResultReceivedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("result_received_at");

                    b.Property<string>("SampleId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("sample_id");

                    b.Property<string>("SendOutId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("send_out_id");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("status");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_send_out_item");

                    b.HasIndex("OrderTestId")
                        .HasDatabaseName("ix_lab_send_out_item_order_test_id");

                    b.HasIndex("SampleId")
                        .HasDatabaseName("ix_lab_send_out_item_sample_id");

                    b.HasIndex("SendOutId")
                        .HasDatabaseName("ix_lab_send_out_item_send_out_id");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_send_out_item_tenant_id");

                    b.ToTable("lab_send_out_item");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabServicePackage", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("code");

                    b.Property<string>("Context")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("context");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<bool>("IsCito")
                        .HasColumnType("boolean")
                        .HasColumnName("is_cito");

                    b.Property<string>("ItemsJson")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("items_json");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("name");

                    b.Property<string>("Purpose")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("purpose");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("SourceVersion")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("source_version");

                    b.Property<DateTime?>("SyncedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("synced_on");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_service_package");

                    b.HasIndex("TenantId", "Code")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_service_package_tenant_id_code");

                    b.ToTable("lab_service_package");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabSettings", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<bool>("AcceptLongBarcodes")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(false)
                        .HasColumnName("accept_long_barcodes");

                    b.Property<bool>("AutoRerouteOffline")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(false)
                        .HasColumnName("auto_reroute_offline");

                    b.Property<string>("BarcodePrefix")
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("barcode_prefix");

                    b.Property<bool>("BlockOnExpiredCalibration")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(false)
                        .HasColumnName("block_on_expired_calibration");

                    b.Property<bool>("BloodGroupJournalOnlyVerified")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(false)
                        .HasColumnName("blood_group_journal_only_verified");

                    b.Property<string>("BloodGroupTestCodes")
                        .IsRequired()
                        .ValueGeneratedOnAdd()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasDefaultValue("BLOOD_ABO")
                        .HasColumnName("blood_group_test_codes");

                    b.Property<int>("CalibrationWarnDays")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("integer")
                        .HasDefaultValue(7)
                        .HasColumnName("calibration_warn_days");

                    b.Property<string>("ClinicProfile")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("clinic_profile");

                    b.Property<double>("ColdChainMaxC")
                        .HasColumnType("double precision")
                        .HasColumnName("cold_chain_max_c");

                    b.Property<double>("ColdChainMinC")
                        .HasColumnType("double precision")
                        .HasColumnName("cold_chain_min_c");

                    b.Property<string>("CompetencyCheckMode")
                        .IsRequired()
                        .ValueGeneratedOnAdd()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasDefaultValue("OFF")
                        .HasColumnName("competency_check_mode");

                    b.Property<bool>("ConclusionTemplatesEnabled")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(true)
                        .HasColumnName("conclusion_templates_enabled");

                    b.Property<int>("CourierMaxTransitMinutes")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("integer")
                        .HasDefaultValue(240)
                        .HasColumnName("courier_max_transit_minutes");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("CriticalEscalationEmployeeId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("critical_escalation_employee_id");

                    b.Property<int>("CriticalEscalationMinutes")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("integer")
                        .HasDefaultValue(30)
                        .HasColumnName("critical_escalation_minutes");

                    b.Property<bool>("CriticalNotifyEnabled")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(false)
                        .HasColumnName("critical_notify_enabled");

                    b.Property<string>("DirectorName")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("director_name");

                    b.Property<int>("DistributionTargetMinutes")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("integer")
                        .HasDefaultValue(15)
                        .HasColumnName("distribution_target_minutes");

                    b.Property<int>("EhealthSessionIdleMinutes")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("integer")
                        .HasDefaultValue(15)
                        .HasColumnName("ehealth_session_idle_minutes");

                    b.Property<int>("EhealthSessionTtlMinutes")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("integer")
                        .HasDefaultValue(30)
                        .HasColumnName("ehealth_session_ttl_minutes");

                    b.Property<bool>("EhealthSubmitInpatient")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(false)
                        .HasColumnName("ehealth_submit_inpatient");

                    b.Property<string>("IdentificationScheme")
                        .IsRequired()
                        .ValueGeneratedOnAdd()
                        .HasMaxLength(24)
                        .HasColumnType("character varying(24)")
                        .HasDefaultValue("TUBE_UNIQUE")
                        .HasColumnName("identification_scheme");

                    b.Property<string>("InterventionCategories")
                        .IsRequired()
                        .ValueGeneratedOnAdd()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasDefaultValue("laboratory_procedure")
                        .HasColumnName("intervention_categories");

                    b.Property<string>("InterventionSyncCron")
                        .IsRequired()
                        .ValueGeneratedOnAdd()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasDefaultValue("0 3 * * *")
                        .HasColumnName("intervention_sync_cron");

                    b.Property<string>("LabelPrinterHost")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("label_printer_host");

                    b.Property<string>("LabelPrinterName")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("label_printer_name");

                    b.Property<int>("LabelPrinterPort")
                        .HasColumnType("integer")
                        .HasColumnName("label_printer_port");

                    b.Property<bool>("LockClosedOrders")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(false)
                        .HasColumnName("lock_closed_orders");

                    b.Property<string>("MisOpenUrlTemplate")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("mis_open_url_template");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<bool>("ModuleBiobank")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(true)
                        .HasColumnName("module_biobank");

                    b.Property<bool>("ModuleBloodGroupJournal")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(true)
                        .HasColumnName("module_blood_group_journal");

                    b.Property<bool>("ModuleClinicPortal")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(false)
                        .HasColumnName("module_clinic_portal");

                    b.Property<bool>("ModuleDoctorPortal")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(false)
                        .HasColumnName("module_doctor_portal");

                    b.Property<bool>("ModuleFinance")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(false)
                        .HasColumnName("module_finance");

                    b.Property<bool>("ModuleMicrobiology")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(true)
                        .HasColumnName("module_microbiology");

                    b.Property<bool>("ModulePathologyExt")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(true)
                        .HasColumnName("module_pathology_ext");

                    b.Property<bool>("ModulePreanalytics")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(false)
                        .HasColumnName("module_preanalytics");

                    b.Property<bool>("ModuleQc")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(true)
                        .HasColumnName("module_qc");

                    b.Property<bool>("ModuleQueue")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(false)
                        .HasColumnName("module_queue");

                    b.Property<bool>("ModuleReagents")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(true)
                        .HasColumnName("module_reagents");

                    b.Property<string>("OrderNumberMask")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_number_mask");

                    b.Property<string>("PanicPhone")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("panic_phone");

                    b.Property<string>("PathDoubleSignTypes")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("path_double_sign_types");

                    b.Property<int>("PathologyCitoTargetMinutes")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("integer")
                        .HasDefaultValue(20)
                        .HasColumnName("pathology_cito_target_minutes");

                    b.Property<int>("PathologyFixationMaxHours")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("integer")
                        .HasDefaultValue(72)
                        .HasColumnName("pathology_fixation_max_hours");

                    b.Property<int>("PathologyFixationMinHours")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("integer")
                        .HasDefaultValue(6)
                        .HasColumnName("pathology_fixation_min_hours");

                    b.Property<bool>("PathologyMirrorToSimplexCabinet")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(false)
                        .HasColumnName("pathology_mirror_to_simplex_cabinet");

                    b.Property<bool>("PreprintedBarcodes")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(false)
                        .HasColumnName("preprinted_barcodes");

                    b.Property<bool>("ProgressiveRelease")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(true)
                        .HasColumnName("progressive_release");

                    b.Property<bool>("ReagentWriteOff")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(false)
                        .HasColumnName("reagent_write_off");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("ReportFooter")
                        .HasColumnType("text")
                        .HasColumnName("report_footer");

                    b.Property<string>("ReportTemplatesJson")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("report_templates_json");

                    b.Property<bool>("RequireCollectChecklist")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(false)
                        .HasColumnName("require_collect_checklist");

                    b.Property<bool>("RequireDistributionConfirmation")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(true)
                        .HasColumnName("require_distribution_confirmation");

                    b.Property<bool>("RequireDoctorVerification")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(true)
                        .HasColumnName("require_doctor_verification");

                    b.Property<int>("RerouteOnOfflineMinutes")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("integer")
                        .HasDefaultValue(30)
                        .HasColumnName("reroute_on_offline_minutes");

                    b.Property<int>("ResultAcceptWindowDays")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("integer")
                        .HasDefaultValue(0)
                        .HasColumnName("result_accept_window_days");

                    b.Property<string>("ResultPublishOn")
                        .IsRequired()
                        .ValueGeneratedOnAdd()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasDefaultValue("RELEASED")
                        .HasColumnName("result_publish_on");

                    b.Property<string>("RhTestCodes")
                        .IsRequired()
                        .ValueGeneratedOnAdd()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasDefaultValue("RH_FACTOR")
                        .HasColumnName("rh_test_codes");

                    b.Property<string>("RoutingStrategy")
                        .IsRequired()
                        .ValueGeneratedOnAdd()
                        .HasMaxLength(24)
                        .HasColumnType("character varying(24)")
                        .HasDefaultValue("PRIORITY_THEN_LOAD")
                        .HasColumnName("routing_strategy");

                    b.Property<bool>("SimplifiedProcess")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(false)
                        .HasColumnName("simplified_process");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("WorkingHours")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("working_hours");

                    b.HasKey("Id")
                        .HasName("pk_lab_settings");

                    b.HasIndex("CriticalEscalationEmployeeId")
                        .HasDatabaseName("ix_lab_settings_critical_escalation_employee_id");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_settings_tenant_id");

                    b.ToTable("lab_settings");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabSop", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("ApprovedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("approved_by_id");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("Description")
                        .HasMaxLength(2000)
                        .HasColumnType("character varying(2000)")
                        .HasColumnName("description");

                    b.Property<string>("DocumentUrl")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("document_url");

                    b.Property<DateTime?>("EffectiveFrom")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("effective_from");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<DateTime?>("ReviewDueAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("review_due_at");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("status");

                    b.Property<string>("TargetCode")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("target_code");

                    b.Property<string>("TargetKind")
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("target_kind");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("Title")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("title");

                    b.Property<string>("Version")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("version");

                    b.HasKey("Id")
                        .HasName("pk_lab_sop");

                    b.HasIndex("TenantId", "Code", "Version")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_sop_tenant_id_code_version");

                    b.ToTable("lab_sop");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabSopAcknowledgement", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<DateTime>("AcknowledgedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("acknowledged_at");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("EmployeeId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("employee_id");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("SopCode")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("sop_code");

                    b.Property<string>("SopId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("sop_id");

                    b.Property<string>("SopVersion")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("sop_version");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_sop_acknowledgement");

                    b.HasIndex("EmployeeId")
                        .HasDatabaseName("ix_lab_sop_acknowledgement_employee_id");

                    b.HasIndex("SopId")
                        .HasDatabaseName("ix_lab_sop_acknowledgement_sop_id");

                    b.HasIndex("TenantId", "SopId", "EmployeeId")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_sop_acknowledgement_tenant_id_sop_id_employee_id");

                    b.ToTable("lab_sop_acknowledgement");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabStaffCompetency", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<DateTime>("AssessedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("assessed_at");

                    b.Property<string>("AssessorId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("assessor_id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("EmployeeId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("employee_id");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("Kind")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("kind");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Note")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("note");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("TargetCode")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("target_code");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<DateTime?>("ValidUntil")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("valid_until");

                    b.HasKey("Id")
                        .HasName("pk_lab_staff_competency");

                    b.HasIndex("EmployeeId")
                        .HasDatabaseName("ix_lab_staff_competency_employee_id");

                    b.HasIndex("TenantId", "EmployeeId", "Kind", "TargetCode")
                        .HasDatabaseName("ix_lab_staff_competency_tenant_id_employee_id_kind_target_code");

                    b.ToTable("lab_staff_competency");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabStainMethod", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<bool>("IsIhc")
                        .HasColumnType("boolean")
                        .HasColumnName("is_ihc");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("name");

                    b.Property<decimal>("Price")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("price");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_stain_method");

                    b.HasIndex("TenantId", "Code")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_stain_method_tenant_id_code");

                    b.ToTable("lab_stain_method");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabStatDaily", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("AnalyzerId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("analyzer_id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<DateTime>("Day")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("day");

                    b.Property<Guid?>("DepartmentId")
                        .HasColumnType("uuid")
                        .HasColumnName("department_id");

                    b.Property<bool>("IsCito")
                        .HasColumnType("boolean")
                        .HasColumnName("is_cito");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("PackageCode")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("package_code");

                    b.Property<string>("ProfileId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("profile_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<int>("Rejected")
                        .HasColumnType("integer")
                        .HasColumnName("rejected");

                    b.Property<int>("Reruns")
                        .HasColumnType("integer")
                        .HasColumnName("reruns");

                    b.Property<string>("Source")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("source");

                    b.Property<double?>("TatP50")
                        .HasColumnType("double precision")
                        .HasColumnName("tat_p50");

                    b.Property<double?>("TatP90")
                        .HasColumnType("double precision")
                        .HasColumnName("tat_p90");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("TestCode")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("test_code");

                    b.Property<int>("Tests")
                        .HasColumnType("integer")
                        .HasColumnName("tests");

                    b.HasKey("Id")
                        .HasName("pk_lab_stat_daily");

                    b.HasIndex("DepartmentId")
                        .HasDatabaseName("ix_lab_stat_daily_department_id");

                    b.HasIndex("TenantId", "Day")
                        .HasDatabaseName("ix_lab_stat_daily_tenant_id_day");

                    b.ToTable("lab_stat_daily");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabSusceptibilityResult", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<int>("AntibioticId")
                        .HasColumnType("integer")
                        .HasColumnName("antibiotic_id");

                    b.Property<string>("BreakpointId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("breakpoint_id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("Interpretation")
                        .IsRequired()
                        .HasMaxLength(4)
                        .HasColumnType("character varying(4)")
                        .HasColumnName("interpretation");

                    b.Property<bool>("IsIntrinsicResistance")
                        .HasColumnType("boolean")
                        .HasColumnName("is_intrinsic_resistance");

                    b.Property<string>("IsolateId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("isolate_id");

                    b.Property<string>("Method")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("method");

                    b.Property<double?>("MicValueMgL")
                        .HasColumnType("double precision")
                        .HasColumnName("mic_value_mg_l");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("OverriddenById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("overridden_by_id");

                    b.Property<string>("OverrideReason")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("override_reason");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<double?>("ZoneDiameterMm")
                        .HasColumnType("double precision")
                        .HasColumnName("zone_diameter_mm");

                    b.HasKey("Id")
                        .HasName("pk_lab_susceptibility_result");

                    b.HasIndex("AntibioticId")
                        .HasDatabaseName("ix_lab_susceptibility_result_antibiotic_id");

                    b.HasIndex("IsolateId")
                        .HasDatabaseName("ix_lab_susceptibility_result_isolate_id");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_susceptibility_result_tenant_id");

                    b.ToTable("lab_susceptibility_result");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabTestDefinition", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<int>("BiomaterialTypeId")
                        .HasColumnType("integer")
                        .HasColumnName("biomaterial_type_id");

                    b.Property<string>("Category")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("category");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<int>("DecimalPlaces")
                        .HasColumnType("integer")
                        .HasColumnName("decimal_places");

                    b.Property<int>("DeltaCheckHours")
                        .HasColumnType("integer")
                        .HasColumnName("delta_check_hours");

                    b.Property<double?>("DeltaCheckMaxPct")
                        .HasColumnType("double precision")
                        .HasColumnName("delta_check_max_pct");

                    b.Property<string>("DropdownOptionsJson")
                        .HasColumnType("text")
                        .HasColumnName("dropdown_options_json");

                    b.Property<string>("Formula")
                        .HasColumnType("text")
                        .HasColumnName("formula");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<bool>("IsQcTracked")
                        .HasColumnType("boolean")
                        .HasColumnName("is_qc_tracked");

                    b.Property<string>("LabSectionId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("lab_section_id");

                    b.Property<string>("LoincCode")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("loinc_code");

                    b.Property<int?>("MaxTestsPerTube")
                        .HasColumnType("integer")
                        .HasColumnName("max_tests_per_tube");

                    b.Property<string>("MethodCode")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("method_code");

                    b.Property<int?>("MethodId")
                        .HasColumnType("integer")
                        .HasColumnName("method_id");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("name");

                    b.Property<string>("NameEn")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("name_en");

                    b.Property<decimal>("Price")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("price");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<double?>("RequiredVolumeMl")
                        .HasColumnType("double precision")
                        .HasColumnName("required_volume_ml");

                    b.Property<bool>("RequiresManualVerification")
                        .HasColumnType("boolean")
                        .HasColumnName("requires_manual_verification");

                    b.Property<bool>("RequiresSeparateTube")
                        .HasColumnType("boolean")
                        .HasColumnName("requires_separate_tube");

                    b.Property<string>("ResultType")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("result_type");

                    b.Property<string>("ShortName")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("short_name");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("TubeCompatibilityGroup")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("tube_compatibility_group");

                    b.Property<int?>("TubeTypeId")
                        .HasColumnType("integer")
                        .HasColumnName("tube_type_id");

                    b.Property<string>("Unit")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("unit");

                    b.Property<int?>("UnitId")
                        .HasColumnType("integer")
                        .HasColumnName("unit_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_test_definition");

                    b.HasIndex("BiomaterialTypeId")
                        .HasDatabaseName("ix_lab_test_definition_biomaterial_type_id");

                    b.HasIndex("LabSectionId")
                        .HasDatabaseName("ix_lab_test_definition_lab_section_id");

                    b.HasIndex("MethodId")
                        .HasDatabaseName("ix_lab_test_definition_method_id");

                    b.HasIndex("TubeTypeId")
                        .HasDatabaseName("ix_lab_test_definition_tube_type_id");

                    b.HasIndex("UnitId")
                        .HasDatabaseName("ix_lab_test_definition_unit_id");

                    b.HasIndex("TenantId", "Code")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_test_definition_tenant_id_code");

                    b.ToTable("lab_test_definition");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabTestProfile", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Category")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("category");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<int?>("DefaultBiomaterialTypeId")
                        .HasColumnType("integer")
                        .HasColumnName("default_biomaterial_type_id");

                    b.Property<int?>("DefaultTubeTypeId")
                        .HasColumnType("integer")
                        .HasColumnName("default_tube_type_id");

                    b.Property<string>("EhealthServiceCatalogServiceId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("ehealth_service_catalog_service_id");

                    b.Property<bool>("FastingRequired")
                        .HasColumnType("boolean")
                        .HasColumnName("fasting_required");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("name");

                    b.Property<string>("NameEn")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("name_en");

                    b.Property<string>("OrganizationServiceId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("organization_service_id");

                    b.Property<decimal>("Price")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("price");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<int>("TurnaroundHours")
                        .HasColumnType("integer")
                        .HasColumnName("turnaround_hours");

                    b.HasKey("Id")
                        .HasName("pk_lab_test_profile");

                    b.HasIndex("EhealthServiceCatalogServiceId")
                        .HasDatabaseName("ix_lab_test_profile_ehealth_service_catalog_service_id");

                    b.HasIndex("OrganizationServiceId")
                        .HasDatabaseName("ix_lab_test_profile_organization_service_id");

                    b.HasIndex("TenantId", "Code")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_test_profile_tenant_id_code");

                    b.ToTable("lab_test_profile");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabTestProfileItem", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<int>("DisplayOrder")
                        .HasColumnType("integer")
                        .HasColumnName("display_order");

                    b.Property<bool>("IsDefaultSelected")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(true)
                        .HasColumnName("is_default_selected");

                    b.Property<bool>("IsRequired")
                        .HasColumnType("boolean")
                        .HasColumnName("is_required");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("ProfileId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("profile_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("TestId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("test_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_test_profile_item");

                    b.HasIndex("ProfileId")
                        .HasDatabaseName("ix_lab_test_profile_item_profile_id");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_test_profile_item_tenant_id");

                    b.HasIndex("TestId")
                        .HasDatabaseName("ix_lab_test_profile_item_test_id");

                    b.ToTable("lab_test_profile_item");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabTestResult", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("AnalyzerFlags")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("analyzer_flags");

                    b.Property<string>("AnalyzerId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("analyzer_id");

                    b.Property<string>("AppliedLayerId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("applied_layer_id");

                    b.Property<string>("AppliedLayerName")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("applied_layer_name");

                    b.Property<string>("AutoVerifyBlockReason")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("auto_verify_block_reason");

                    b.Property<string>("CalcFormula")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("calc_formula");

                    b.Property<string>("CalcInputsJson")
                        .HasColumnType("text")
                        .HasColumnName("calc_inputs_json");

                    b.Property<string>("CalibrationId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("calibration_id");

                    b.Property<string>("CalibrationWarning")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("calibration_warning");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<double?>("CritHigh")
                        .HasColumnType("double precision")
                        .HasColumnName("crit_high");

                    b.Property<double?>("CritLow")
                        .HasColumnType("double precision")
                        .HasColumnName("crit_low");

                    b.Property<bool>("DeltaAlert")
                        .HasColumnType("boolean")
                        .HasColumnName("delta_alert");

                    b.Property<double?>("DeltaPercent")
                        .HasColumnType("double precision")
                        .HasColumnName("delta_percent");

                    b.Property<double?>("DilutionFactor")
                        .HasColumnType("double precision")
                        .HasColumnName("dilution_factor");

                    b.Property<DateTime>("EnteredAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("entered_at");

                    b.Property<string>("EnteredById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("entered_by_id");

                    b.Property<string>("ExternalReference")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("external_reference");

                    b.Property<string>("Flag")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("flag");

                    b.Property<bool>("IsAutoVerified")
                        .HasColumnType("boolean")
                        .HasColumnName("is_auto_verified");

                    b.Property<bool>("IsCalculated")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(false)
                        .HasColumnName("is_calculated");

                    b.Property<DateTime?>("MeasuredAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("measured_at");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<double?>("NormHigh")
                        .HasColumnType("double precision")
                        .HasColumnName("norm_high");

                    b.Property<double?>("NormLow")
                        .HasColumnType("double precision")
                        .HasColumnName("norm_low");

                    b.Property<double?>("NumericValue")
                        .HasColumnType("double precision")
                        .HasColumnName("numeric_value");

                    b.Property<string>("OperatorComment")
                        .HasMaxLength(1024)
                        .HasColumnType("character varying(1024)")
                        .HasColumnName("operator_comment");

                    b.Property<string>("OrderTestId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_test_id");

                    b.Property<bool>("OutOfLinearity")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(false)
                        .HasColumnName("out_of_linearity");

                    b.Property<string>("PerformerId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("performer_id");

                    b.Property<DateTime?>("PreviousAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("previous_at");

                    b.Property<double?>("PreviousValue")
                        .HasColumnType("double precision")
                        .HasColumnName("previous_value");

                    b.Property<string>("RawMessageId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("raw_message_id");

                    b.Property<double?>("RawValue")
                        .HasColumnType("double precision")
                        .HasColumnName("raw_value");

                    b.Property<string>("ReagentLotId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("reagent_lot_id");

                    b.Property<string>("ReagentLotNumber")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("reagent_lot_number");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("ReferenceDisplay")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("reference_display");

                    b.Property<string>("ReportText")
                        .HasColumnType("text")
                        .HasColumnName("report_text");

                    b.Property<string>("StringValue")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("string_value");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("Unit")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("unit");

                    b.Property<string>("VerificationComment")
                        .HasMaxLength(1024)
                        .HasColumnType("character varying(1024)")
                        .HasColumnName("verification_comment");

                    b.Property<DateTime?>("VerifiedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("verified_at");

                    b.Property<string>("VerifiedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("verified_by_id");

                    b.Property<int>("Version")
                        .HasColumnType("integer")
                        .HasColumnName("version");

                    b.HasKey("Id")
                        .HasName("pk_lab_test_result");

                    b.HasIndex("AnalyzerId")
                        .HasDatabaseName("ix_lab_test_result_analyzer_id");

                    b.HasIndex("OrderTestId")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_test_result_order_test_id");

                    b.HasIndex("TenantId", "EnteredAt")
                        .HasDatabaseName("ix_lab_test_result_tenant_id_entered_at");

                    b.HasIndex("TenantId", "Flag")
                        .HasDatabaseName("ix_lab_test_result_tenant_id_flag");

                    b.ToTable("lab_test_result");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabTestSynonym", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("Language")
                        .IsRequired()
                        .HasMaxLength(8)
                        .HasColumnType("character varying(8)")
                        .HasColumnName("language");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("Synonym")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("synonym");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("TestCode")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("test_code");

                    b.HasKey("Id")
                        .HasName("pk_lab_test_synonym");

                    b.HasIndex("TenantId", "TestCode", "Synonym")
                        .HasDatabaseName("ix_lab_test_synonym_tenant_id_test_code_synonym");

                    b.ToTable("lab_test_synonym");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabTransportContainer", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Barcode")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("barcode");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<int>("DamagedCount")
                        .HasColumnType("integer")
                        .HasColumnName("damaged_count");

                    b.Property<Guid>("DestinationDepartmentId")
                        .HasColumnType("uuid")
                        .HasColumnName("destination_department_id");

                    b.Property<DateTime?>("DispatchedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("dispatched_at");

                    b.Property<string>("DispatchedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("dispatched_by_id");

                    b.Property<string>("ExtraBarcodesJson")
                        .HasColumnType("text")
                        .HasColumnName("extra_barcodes_json");

                    b.Property<int>("ExtraCount")
                        .HasColumnType("integer")
                        .HasColumnName("extra_count");

                    b.Property<bool>("IsColdChainViolated")
                        .HasColumnType("boolean")
                        .HasColumnName("is_cold_chain_violated");

                    b.Property<string>("ManifestId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("manifest_id");

                    b.Property<int>("MissingCount")
                        .HasColumnType("integer")
                        .HasColumnName("missing_count");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Notes")
                        .HasColumnType("text")
                        .HasColumnName("notes");

                    b.Property<Guid>("OriginDepartmentId")
                        .HasColumnType("uuid")
                        .HasColumnName("origin_department_id");

                    b.Property<DateTime?>("PackedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("packed_at");

                    b.Property<string>("PackedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("packed_by_id");

                    b.Property<DateTime?>("ReceivedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("received_at");

                    b.Property<string>("ReceivedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("received_by_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<DateTime?>("ReturnedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("returned_at");

                    b.Property<string>("ReturnedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("returned_by_id");

                    b.Property<DateTime?>("SealedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("sealed_at");

                    b.Property<string>("SealedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("sealed_by_id");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("status");

                    b.Property<double?>("TemperatureReceipt")
                        .HasColumnType("double precision")
                        .HasColumnName("temperature_receipt");

                    b.Property<double?>("TemperatureSeal")
                        .HasColumnType("double precision")
                        .HasColumnName("temperature_seal");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("TypeId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("type_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_transport_container");

                    b.HasIndex("DestinationDepartmentId")
                        .HasDatabaseName("ix_lab_transport_container_destination_department_id");

                    b.HasIndex("ManifestId")
                        .HasDatabaseName("ix_lab_transport_container_manifest_id");

                    b.HasIndex("OriginDepartmentId")
                        .HasDatabaseName("ix_lab_transport_container_origin_department_id");

                    b.HasIndex("TypeId")
                        .HasDatabaseName("ix_lab_transport_container_type_id");

                    b.HasIndex("TenantId", "Barcode")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_transport_container_tenant_id_barcode");

                    b.HasIndex("TenantId", "Status")
                        .HasDatabaseName("ix_lab_transport_container_tenant_id_status");

                    b.ToTable("lab_transport_container");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabTransportContainerEvent", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<DateTime>("At")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("at");

                    b.Property<string>("ContainerId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("container_id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("Details")
                        .HasMaxLength(1024)
                        .HasColumnType("character varying(1024)")
                        .HasColumnName("details");

                    b.Property<string>("EmployeeId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("employee_id");

                    b.Property<string>("EventType")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("event_type");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<int?>("Position")
                        .HasColumnType("integer")
                        .HasColumnName("position");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("SampleBarcode")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("sample_barcode");

                    b.Property<double?>("Temperature")
                        .HasColumnType("double precision")
                        .HasColumnName("temperature");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_transport_container_event");

                    b.HasIndex("ContainerId")
                        .HasDatabaseName("ix_lab_transport_container_event_container_id");

                    b.HasIndex("TenantId", "ContainerId", "At")
                        .HasDatabaseName("ix_lab_transport_container_event_tenant_id_container_id_at");

                    b.ToTable("lab_transport_container_event");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabTransportContainerItem", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Barcode")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("barcode");

                    b.Property<string>("ContainerId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("container_id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<DateTime>("PackedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("packed_at");

                    b.Property<string>("PackedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("packed_by_id");

                    b.Property<int>("Position")
                        .HasColumnType("integer")
                        .HasColumnName("position");

                    b.Property<DateTime?>("ReceivedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("received_at");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("SampleId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("sample_id");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("status");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_transport_container_item");

                    b.HasIndex("ContainerId")
                        .HasDatabaseName("ix_lab_transport_container_item_container_id");

                    b.HasIndex("SampleId")
                        .HasDatabaseName("ix_lab_transport_container_item_sample_id");

                    b.HasIndex("TenantId", "SampleId")
                        .HasDatabaseName("ix_lab_transport_container_item_tenant_id_sample_id");

                    b.HasIndex("TenantId", "ContainerId", "Position")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_transport_container_item_tenant_id_container_id_position");

                    b.HasIndex("TenantId", "ContainerId", "SampleId")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_transport_container_item_tenant_id_container_id_sample_id");

                    b.ToTable("lab_transport_container_item");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabTransportContainerType", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<int>("Capacity")
                        .HasColumnType("integer")
                        .HasColumnName("capacity");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<bool>("IsReusable")
                        .HasColumnType("boolean")
                        .HasColumnName("is_reusable");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("name");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<double?>("TempMaxC")
                        .HasColumnType("double precision")
                        .HasColumnName("temp_max_c");

                    b.Property<double?>("TempMinC")
                        .HasColumnType("double precision")
                        .HasColumnName("temp_min_c");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_transport_container_type");

                    b.HasIndex("TenantId", "Code")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_transport_container_type_tenant_id_code");

                    b.ToTable("lab_transport_container_type");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabTubeType", b =>
                {
                    b.Property<int>("Id")
                        .HasColumnType("integer")
                        .HasColumnName("id");

                    b.Property<string>("Anticoagulant")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("anticoagulant");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("code");

                    b.Property<string>("ColorCode")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("color_code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<int>("InversionsCount")
                        .HasColumnType("integer")
                        .HasColumnName("inversions_count");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<int?>("MaxTestsPerTube")
                        .HasColumnType("integer")
                        .HasColumnName("max_tests_per_tube");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("name");

                    b.Property<int>("OrderOfDrawIndex")
                        .HasColumnType("integer")
                        .HasColumnName("order_of_draw_index");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<double?>("UsableVolumeMl")
                        .HasColumnType("double precision")
                        .HasColumnName("usable_volume_ml");

                    b.Property<double>("VolumeMl")
                        .HasColumnType("double precision")
                        .HasColumnName("volume_ml");

                    b.HasKey("Id")
                        .HasName("pk_lab_tube_type");

                    b.ToTable("lab_tube_type");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabUnit", b =>
                {
                    b.Property<int>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("integer")
                        .HasColumnName("id");

                    NpgsqlPropertyBuilderExtensions.UseIdentityByDefaultColumn(b.Property<int>("Id"));

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("Dimension")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("dimension");

                    b.Property<string>("FullName")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("full_name");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("name");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<int>("SortOrder")
                        .HasColumnType("integer")
                        .HasColumnName("sort_order");

                    b.Property<string>("SystemKind")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("system_kind");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_unit");

                    b.HasIndex("TenantId", "Code")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_unit_tenant_id_code");

                    b.ToTable("lab_unit");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabUnitConversion", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<double>("Factor")
                        .HasColumnType("double precision")
                        .HasColumnName("factor");

                    b.Property<int>("FromUnitId")
                        .HasColumnType("integer")
                        .HasColumnName("from_unit_id");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Note")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("note");

                    b.Property<double>("Offset")
                        .HasColumnType("double precision")
                        .HasColumnName("offset");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("TestCode")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("test_code");

                    b.Property<int>("ToUnitId")
                        .HasColumnType("integer")
                        .HasColumnName("to_unit_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_unit_conversion");

                    b.HasIndex("FromUnitId")
                        .HasDatabaseName("ix_lab_unit_conversion_from_unit_id");

                    b.HasIndex("ToUnitId")
                        .HasDatabaseName("ix_lab_unit_conversion_to_unit_id");

                    b.HasIndex("TenantId", "TestCode", "FromUnitId", "ToUnitId")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_unit_conversion_tenant_id_test_code_from_unit_id_to_unit_id");

                    b.ToTable("lab_unit_conversion");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabUnmatchedResult", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("AnalyzerCode")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("analyzer_code");

                    b.Property<string>("AnalyzerId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("analyzer_id");

                    b.Property<string>("Barcode")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("barcode");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("Flags")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("flags");

                    b.Property<bool>("IsLinked")
                        .HasColumnType("boolean")
                        .HasColumnName("is_linked");

                    b.Property<string>("LinkedOrderTestId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("linked_order_test_id");

                    b.Property<DateTime?>("MeasuredAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("measured_at");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("RawMessageId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("raw_message_id");

                    b.Property<string>("Reason")
                        .IsRequired()
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("reason");

                    b.Property<DateTime>("ReceivedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("received_at");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("Unit")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("unit");

                    b.Property<string>("Value")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("value");

                    b.HasKey("Id")
                        .HasName("pk_lab_unmatched_result");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_unmatched_result_tenant_id");

                    b.ToTable("lab_unmatched_result");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabWorkCalendarDay", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<DateTime>("Day")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("day");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("Kind")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("kind");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("name");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_work_calendar");

                    b.HasIndex("TenantId", "Day")
                        .IsUnique()
                        .HasDatabaseName("ix_lab_work_calendar_tenant_id_day");

                    b.ToTable("lab_work_calendar");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabWorkflowTemplate", b =>
                {
                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("Code")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("name");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("StagesJson")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("stages_json");

                    b.HasKey("TenantId", "Code")
                        .HasName("pk_lab_workflow_template");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_workflow_template_tenant_id");

                    b.ToTable("lab_workflow_template");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabWorklistBatch", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("AnalyzerId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("analyzer_id");

                    b.Property<string>("BatchCode")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("batch_code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<string>("CreatedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by_id");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("ItemsJson")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("items_json");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("Status")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("status");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_lab_worklist_batch");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_lab_worklist_batch_tenant_id");

                    b.ToTable("lab_worklist_batch");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.MisDiagnosticReport", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Caption")
                        .HasColumnType("text")
                        .HasColumnName("caption");

                    b.Property<string>("Comment")
                        .HasColumnType("text")
                        .HasColumnName("comment");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("Description")
                        .HasMaxLength(3000)
                        .HasColumnType("character varying(3000)")
                        .HasColumnName("description");

                    b.Property<string>("DiagnosticReportCategoryId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("diagnostic_report_category_id");

                    b.Property<string>("DivisionId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("division_id");

                    b.Property<string>("DocumentTypeId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("document_type_id");

                    b.Property<DateTime?>("EffectiveDateTimeEnd")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("effective_date_time_end");

                    b.Property<DateTime?>("EffectiveDateTimeStart")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("effective_date_time_start");

                    b.Property<string>("EhealthId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("ehealth_id");

                    b.Property<string>("EhealthIncomingMedicalReferralId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("ehealth_incoming_medical_referral_id");

                    b.Property<string>("EhealthServiceCatalogServiceId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("ehealth_service_catalog_service_id");

                    b.Property<bool>("IsPerformerString")
                        .HasColumnType("boolean")
                        .HasColumnName("is_performer_string");

                    b.Property<bool>("IsPrimarySource")
                        .HasColumnType("boolean")
                        .HasColumnName("is_primary_source");

                    b.Property<DateTime?>("IssuedAt")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("issued_at");

                    b.Property<string>("LegalEntityId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("legal_entity_id");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("PatientCardId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("patient_card_id");

                    b.Property<string>("PerformerId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("performer_id");

                    b.Property<string>("PerformerString")
                        .HasColumnType("text")
                        .HasColumnName("performer_string");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("RecordedById")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("recorded_by_id");

                    b.Property<DateTime>("RegDate")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("reg_date");

                    b.Property<string>("RegNumber")
                        .HasColumnType("text")
                        .HasColumnName("reg_number");

                    b.Property<int>("Status")
                        .HasColumnType("integer")
                        .HasColumnName("status");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_mis_diagnostic_report");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_mis_diagnostic_report_tenant_id");

                    b.ToTable("mis_diagnostic_report");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.MisPatientInsurance", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Note")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("note");

                    b.Property<string>("PatientCardId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("patient_card_id");

                    b.Property<string>("PayerId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("payer_id");

                    b.Property<string>("PolicyNumber")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("policy_number");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<DateTime?>("ValidFrom")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("valid_from");

                    b.Property<DateTime?>("ValidTo")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("valid_to");

                    b.HasKey("Id")
                        .HasName("pk_mis_patient_insurance");

                    b.HasIndex("PatientCardId")
                        .HasDatabaseName("ix_mis_patient_insurance_patient_card_id");

                    b.HasIndex("PayerId")
                        .HasDatabaseName("ix_mis_patient_insurance_payer_id");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_mis_patient_insurance_tenant_id");

                    b.ToTable("mis_patient_insurance");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.OrdOrderIdentifier", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("OrderId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("order_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("System")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("system");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("Value")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("value");

                    b.HasKey("Id")
                        .HasName("pk_ord_order_identifier");

                    b.HasIndex("OrderId")
                        .HasDatabaseName("ix_ord_order_identifier_order_id");

                    b.HasIndex("TenantId", "System", "Value")
                        .HasDatabaseName("ix_ord_order_identifier_tenant_id_system_value");

                    b.ToTable("ord_order_identifier");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.OrdPatient", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<DateTime?>("Birthday")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("birthday");

                    b.Property<string>("Caption")
                        .HasMaxLength(300)
                        .HasColumnType("character varying(300)")
                        .HasColumnName("caption");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("Email")
                        .HasMaxLength(129)
                        .HasColumnType("character varying(129)")
                        .HasColumnName("email");

                    b.Property<string>("FirstNameLatin")
                        .HasMaxLength(100)
                        .HasColumnType("character varying(100)")
                        .HasColumnName("first_name_latin");

                    b.Property<string>("GenderId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("gender_id");

                    b.Property<string>("Ipn")
                        .HasMaxLength(10)
                        .HasColumnType("character varying(10)")
                        .HasColumnName("ipn");

                    b.Property<string>("LastName")
                        .HasMaxLength(100)
                        .HasColumnType("character varying(100)")
                        .HasColumnName("last_name");

                    b.Property<string>("LastNameLatin")
                        .HasMaxLength(100)
                        .HasColumnType("character varying(100)")
                        .HasColumnName("last_name_latin");

                    b.Property<string>("Location")
                        .HasMaxLength(250)
                        .HasColumnType("character varying(250)")
                        .HasColumnName("location");

                    b.Property<string>("MiddleName")
                        .HasMaxLength(100)
                        .HasColumnType("character varying(100)")
                        .HasColumnName("middle_name");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .HasMaxLength(100)
                        .HasColumnType("character varying(100)")
                        .HasColumnName("name");

                    b.Property<string>("Phone")
                        .HasMaxLength(50)
                        .HasColumnType("character varying(50)")
                        .HasColumnName("phone");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("Sex")
                        .IsRequired()
                        .ValueGeneratedOnAdd()
                        .HasMaxLength(8)
                        .HasColumnType("character varying(8)")
                        .HasDefaultValue("unknown")
                        .HasColumnName("sex");

                    b.Property<bool>("SubscribedToNotifications")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("boolean")
                        .HasDefaultValue(false)
                        .HasColumnName("subscribed_to_notifications");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_ord_patient");

                    b.HasIndex("TenantId", "Caption")
                        .HasDatabaseName("ix_ord_patient_tenant_id_caption");

                    b.HasIndex("TenantId", "LastName", "Name")
                        .HasDatabaseName("ix_ord_patient_tenant_id_last_name_name");

                    b.ToTable("ord_patient");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.OrdPatientIdentifier", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("PatientId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("patient_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<string>("System")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("system");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("Value")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("value");

                    b.HasKey("Id")
                        .HasName("pk_ord_patient_identifier");

                    b.HasIndex("PatientId")
                        .HasDatabaseName("ix_ord_patient_identifier_patient_id");

                    b.HasIndex("TenantId", "System", "Value")
                        .IsUnique()
                        .HasDatabaseName("ix_ord_patient_identifier_tenant_id_system_value");

                    b.ToTable("ord_patient_identifier");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.OrdPatientInsurance", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Note")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("note");

                    b.Property<string>("PatientCardId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("patient_card_id");

                    b.Property<string>("PayerId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("payer_id");

                    b.Property<string>("PolicyNumber")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("policy_number");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<DateTime?>("ValidFrom")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("valid_from");

                    b.Property<DateTime?>("ValidTo")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("valid_to");

                    b.HasKey("Id")
                        .HasName("pk_ord_patient_insurance");

                    b.HasIndex("PatientCardId")
                        .HasDatabaseName("ix_ord_patient_insurance_patient_card_id");

                    b.HasIndex("PayerId")
                        .HasDatabaseName("ix_ord_patient_insurance_payer_id");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_ord_patient_insurance_tenant_id");

                    b.ToTable("ord_patient_insurance");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.OrdRequester", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("Identifiers")
                        .IsRequired()
                        .ValueGeneratedOnAdd()
                        .HasColumnType("jsonb")
                        .HasColumnName("identifiers")
                        .HasDefaultValueSql("'[]'::jsonb");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("name");

                    b.Property<string>("Organization")
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("organization");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_ord_requester");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_ord_requester_tenant_id");

                    b.ToTable("ord_requester");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.OrgEmployee", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Caption")
                        .HasColumnType("text")
                        .HasColumnName("caption");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<Guid?>("DepartmentId")
                        .HasColumnType("uuid")
                        .HasColumnName("department_id");

                    b.Property<string>("DepartmentSectionId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("department_section_id");

                    b.Property<bool>("HasScheduleWithPartner")
                        .HasColumnType("boolean")
                        .HasColumnName("has_schedule_with_partner");

                    b.Property<Guid>("MembershipId")
                        .ValueGeneratedOnAddOrUpdate()
                        .HasColumnType("uuid")
                        .HasColumnName("membership_id")
                        .HasComputedColumnSql("id::uuid", true);

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("PersonId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("person_id");

                    b.Property<string>("PositionTypeId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("position_type_id");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<DateTime?>("WorkingStartDate")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("working_start_date");

                    b.HasKey("Id")
                        .HasName("pk_org_employee");

                    b.HasIndex("DepartmentId")
                        .HasDatabaseName("ix_org_employee_department_id");

                    b.HasIndex("MembershipId")
                        .IsUnique()
                        .HasDatabaseName("ix_org_employee_membership_id");

                    b.HasIndex("PersonId")
                        .HasDatabaseName("ix_org_employee_person_id");

                    b.HasIndex("PositionTypeId")
                        .HasDatabaseName("ix_org_employee_position_type_id");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_org_employee_tenant_id");

                    b.ToTable("org_employee");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.OrgOrganizationService", b =>
                {
                    b.Property<string>("Id")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("id");

                    b.Property<string>("Caption")
                        .HasColumnType("text")
                        .HasColumnName("caption");

                    b.Property<short>("Duration")
                        .HasColumnType("smallint")
                        .HasColumnName("duration");

                    b.Property<decimal?>("Price")
                        .HasColumnType("NUMERIC(18,2)")
                        .HasColumnName("price");

                    b.Property<string>("ProfileId")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("profile_id");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.HasKey("Id")
                        .HasName("pk_org_organization_service");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_org_organization_service_tenant_id");

                    b.ToTable("org_organization_service");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.TnDivision", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<string>("Address")
                        .HasColumnType("text")
                        .HasColumnName("address");

                    b.Property<string>("Code")
                        .IsRequired()
                        .HasMaxLength(10)
                        .HasColumnType("character varying(10)")
                        .HasColumnName("code");

                    b.Property<string>("CreatedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("created_by");

                    b.Property<DateTime>("CreatedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("created_on");

                    b.Property<string>("DepartmentTypeId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("department_type_id");

                    b.Property<bool>("IsActive")
                        .HasColumnType("boolean")
                        .HasColumnName("is_active");

                    b.Property<string>("ModifiedBy")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("modified_by");

                    b.Property<DateTime?>("ModifiedOn")
                        .HasColumnType("timestamp without time zone")
                        .HasColumnName("modified_on");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasColumnType("text")
                        .HasColumnName("name");

                    b.Property<string>("Phone")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("phone");

                    b.Property<int>("RecordState")
                        .HasColumnType("integer")
                        .HasColumnName("record_state");

                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("Type")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("type");

                    b.HasKey("Id")
                        .HasName("pk_tn_division");

                    b.HasIndex("DepartmentTypeId")
                        .HasDatabaseName("ix_tn_division_department_type_id");

                    b.HasIndex("TenantId", "Code")
                        .IsUnique()
                        .HasDatabaseName("ix_tn_division_tenant_id_code");

                    b.ToTable("tn_division");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.TnRequisites", b =>
                {
                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("Address")
                        .HasMaxLength(512)
                        .HasColumnType("character varying(512)")
                        .HasColumnName("address");

                    b.Property<string>("Edrpou")
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("edrpou");

                    b.Property<string>("Email")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("email");

                    b.Property<string>("LegalName")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("character varying(256)")
                        .HasColumnName("legal_name");

                    b.Property<string>("LicenseNumber")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("license_number");

                    b.Property<string>("LogoUrl")
                        .HasColumnType("text")
                        .HasColumnName("logo_url");

                    b.Property<string>("Phone")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("phone");

                    b.HasKey("TenantId")
                        .HasName("pk_tn_requisites");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_tn_requisites_tenant_id");

                    b.ToTable("tn_requisites");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.TnSequence", b =>
                {
                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("Key")
                        .HasMaxLength(128)
                        .HasColumnType("character varying(128)")
                        .HasColumnName("key");

                    b.Property<string>("ScopeKey")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("scope_key");

                    b.Property<long>("Value")
                        .HasColumnType("bigint")
                        .HasColumnName("value");

                    b.HasKey("TenantId", "Key", "ScopeKey")
                        .HasName("pk_tn_sequence");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_tn_sequence_tenant_id");

                    b.ToTable("tn_sequence");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.TnSettings", b =>
                {
                    b.Property<Guid>("TenantId")
                        .HasColumnType("uuid")
                        .HasColumnName("tenant_id");

                    b.Property<string>("CriticalityColorsJson")
                        .HasColumnType("text")
                        .HasColumnName("criticality_color_markers");

                    b.Property<string>("DecimalSeparator")
                        .HasMaxLength(1)
                        .HasColumnType("character varying(1)")
                        .HasColumnName("decimal_separator");

                    b.Property<string>("EhealthClientId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("ehealth_client_id");

                    b.Property<string>("EhealthLegalEntityId")
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("ehealth_legal_entity_id");

                    b.Property<string>("ReportDateFormat")
                        .HasMaxLength(32)
                        .HasColumnType("character varying(32)")
                        .HasColumnName("date_format");

                    b.Property<string>("ReportLanguage")
                        .HasMaxLength(8)
                        .HasColumnType("character varying(8)")
                        .HasColumnName("default_form_language");

                    b.Property<string>("StatusColorsJson")
                        .HasColumnType("text")
                        .HasColumnName("status_color_markers");

                    b.HasKey("TenantId")
                        .HasName("pk_tn_settings");

                    b.HasIndex("TenantId")
                        .HasDatabaseName("ix_tn_settings_tenant_id");

                    b.ToTable("tn_settings");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.TnTenant", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uuid")
                        .HasColumnName("id");

                    b.Property<DateTime>("CreatedAt")
                        .HasColumnType("timestamp with time zone")
                        .HasColumnName("created_at");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(300)
                        .HasColumnType("character varying(300)")
                        .HasColumnName("name");

                    b.Property<string>("TimeZone")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("character varying(64)")
                        .HasColumnName("time_zone");

                    b.Property<string>("Type")
                        .IsRequired()
                        .HasMaxLength(16)
                        .HasColumnType("character varying(16)")
                        .HasColumnName("type");

                    b.HasKey("Id")
                        .HasName("pk_tn_tenant");

                    b.ToTable("tn_tenant");
                });

            modelBuilder.Entity("Core.Security.Models.FieldRight", b =>
                {
                    b.HasOne("Core.Security.Models.Right", "Right")
                        .WithMany("FieldRights")
                        .HasForeignKey("RightId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_sys_field_right_right_id");

                    b.Navigation("Right");
                });

            modelBuilder.Entity("Core.Security.Models.ProfileOperationRight", b =>
                {
                    b.HasOne("Core.Security.Models.OperationRight", "OperationRight")
                        .WithMany("Profiles")
                        .HasForeignKey("OperationRightId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_sys_profile_operation_right_operation_right_id");

                    b.HasOne("Core.Security.Models.Profile", "Profile")
                        .WithMany("OperationRights")
                        .HasForeignKey("ProfileId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_sys_profile_operation_right_profile_id");

                    b.Navigation("OperationRight");

                    b.Navigation("Profile");
                });

            modelBuilder.Entity("Core.Security.Models.ProfileRight", b =>
                {
                    b.HasOne("Core.Security.Models.Profile", "Profile")
                        .WithMany("Rights")
                        .HasForeignKey("ProfileId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_sys_profile_right_profile_id");

                    b.HasOne("Core.Security.Models.Right", "Right")
                        .WithMany("Profiles")
                        .HasForeignKey("RightId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_sys_profile_right_right_id");

                    b.Navigation("Profile");

                    b.Navigation("Right");
                });

            modelBuilder.Entity("Core.Security.Models.ProfileRole", b =>
                {
                    b.HasOne("Core.Security.Models.Profile", "Profile")
                        .WithMany("Roles")
                        .HasForeignKey("ProfileId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_sys_profile_role_profile_id");

                    b.HasOne("Core.Security.Models.Role", "Role")
                        .WithMany("Profiles")
                        .HasForeignKey("RoleId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_sys_profile_role_role_id");

                    b.Navigation("Profile");

                    b.Navigation("Role");
                });

            modelBuilder.Entity("Core.Security.Models.RoleOperationRight", b =>
                {
                    b.HasOne("Core.Security.Models.OperationRight", "OperationRight")
                        .WithMany("Roles")
                        .HasForeignKey("OperationRightId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_sys_role_operation_right_operation_right_id");

                    b.HasOne("Core.Security.Models.Role", "Role")
                        .WithMany("OperationRights")
                        .HasForeignKey("RoleId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_sys_role_operation_right_role_id");

                    b.Navigation("OperationRight");

                    b.Navigation("Role");
                });

            modelBuilder.Entity("Core.Security.Models.RoleRight", b =>
                {
                    b.HasOne("Core.Security.Models.Right", "Right")
                        .WithMany("Roles")
                        .HasForeignKey("RightId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_sys_role_right_right_id");

                    b.HasOne("Core.Security.Models.Role", "Role")
                        .WithMany("Rights")
                        .HasForeignKey("RoleId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_sys_role_right_role_id");

                    b.Navigation("Right");

                    b.Navigation("Role");
                });

            modelBuilder.Entity("Core.Security.Models.RowLevelRight", b =>
                {
                    b.HasOne("Core.Security.Models.Profile", null)
                        .WithMany("RowLevelRights")
                        .HasForeignKey("ProfileId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_sys_row_level_right_profile_id");
                });

            modelBuilder.Entity("Core.Security.Models.RowLevelSecurityObject", b =>
                {
                    b.HasOne("Core.Security.Models.RowLevelRight", "RowLevelRight")
                        .WithMany("RowLevelSecurityObjects")
                        .HasForeignKey("RowLevelRightId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_sys_row_level_security_object_row_level_right_id");

                    b.Navigation("RowLevelRight");
                });

            modelBuilder.Entity("Core.Security.Models.UserProfile", b =>
                {
                    b.HasOne("Core.Security.Models.Profile", "Profile")
                        .WithMany()
                        .HasForeignKey("ProfileId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_sys_user_profile_profile_id");

                    b.Navigation("Profile");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.CmnPerson", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.CmnEnumRecord", "Gender")
                        .WithMany()
                        .HasForeignKey("GenderId")
                        .HasConstraintName("fk_cmn_person_gender_id");

                    b.Navigation("Gender");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.EheIncomingMedicalReferral", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.OrdPatient", "PatientCard")
                        .WithMany()
                        .HasForeignKey("PatientCardId")
                        .HasConstraintName("fk_ehe_incoming_medical_referral_patient_card_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.CmnEnumRecord", "ProcessingStatus")
                        .WithMany()
                        .HasForeignKey("ProcessingStatusInEhealthId")
                        .HasConstraintName("fk_ehe_incoming_medical_referral_processing_status_in_ehealth_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.EheServiceCatalogService", "ServiceCatalogService")
                        .WithMany()
                        .HasForeignKey("ServiceCatalogServiceId")
                        .HasConstraintName("fk_ehe_incoming_medical_referral_service_catalog_service_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.CmnEnumRecord", "Status")
                        .WithMany()
                        .HasForeignKey("StatusId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_ehe_incoming_medical_referral_status_id");

                    b.Navigation("PatientCard");

                    b.Navigation("ProcessingStatus");

                    b.Navigation("ServiceCatalogService");

                    b.Navigation("Status");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.EhePaperMedicalReferral", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.OrdPatient", "PatientCard")
                        .WithMany()
                        .HasForeignKey("PatientCardId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_ehe_paper_medical_referral_patient_card_id");

                    b.Navigation("PatientCard");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.IdMembership", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.TnTenant", null)
                        .WithMany()
                        .HasForeignKey("TenantId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("fk_id_membership_tenant_id");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.IdMembershipDivision", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.TnDivision", "Division")
                        .WithMany()
                        .HasForeignKey("DivisionId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_id_membership_division_division_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.IdMembership", "Membership")
                        .WithMany()
                        .HasForeignKey("MembershipId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_id_membership_division_membership_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.TnTenant", null)
                        .WithMany()
                        .HasForeignKey("TenantId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("fk_id_membership_division_tenant_id");

                    b.Navigation("Division");

                    b.Navigation("Membership");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.IdMembershipRole", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.IdMembership", "Membership")
                        .WithMany()
                        .HasForeignKey("MembershipId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_id_membership_role_membership_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.IdRole", "Role")
                        .WithMany()
                        .HasForeignKey("RoleId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_id_membership_role_role_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.TnTenant", null)
                        .WithMany()
                        .HasForeignKey("TenantId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("fk_id_membership_role_tenant_id");

                    b.Navigation("Membership");

                    b.Navigation("Role");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.IdRole", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.TnTenant", null)
                        .WithMany()
                        .HasForeignKey("TenantId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("fk_id_role_tenant_id");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.IdRolePermission", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.IdPermission", "Permission")
                        .WithMany()
                        .HasForeignKey("PermissionCode")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_id_role_permission_permission_code");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.IdRole", "Role")
                        .WithMany()
                        .HasForeignKey("RoleId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_id_role_permission_role_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.TnTenant", null)
                        .WithMany()
                        .HasForeignKey("TenantId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("fk_id_role_permission_tenant_id");

                    b.Navigation("Permission");

                    b.Navigation("Role");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.IdUser", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.TnTenant", "DefaultTenant")
                        .WithMany()
                        .HasForeignKey("DefaultTenantId")
                        .HasConstraintName("fk_id_user_default_tenant_id");

                    b.Navigation("DefaultTenant");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabAnalyzer", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabAnalyzerType", "AnalyzerType")
                        .WithMany()
                        .HasForeignKey("AnalyzerTypeId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_analyzer_analyzer_type_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabConnectorInstallation", "Connector")
                        .WithMany("Analyzers")
                        .HasForeignKey("ConnectorId")
                        .HasConstraintName("fk_lab_analyzer_connector_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.TnDivision", "Department")
                        .WithMany()
                        .HasForeignKey("DepartmentId")
                        .HasConstraintName("fk_lab_analyzer_department_id");

                    b.Navigation("AnalyzerType");

                    b.Navigation("Connector");

                    b.Navigation("Department");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabAnalyzerLockout", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabAnalyzer", "Analyzer")
                        .WithMany()
                        .HasForeignKey("AnalyzerId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_analyzer_lockout_analyzer_id");

                    b.Navigation("Analyzer");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabAnalyzerMessage", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabAnalyzer", "Analyzer")
                        .WithMany()
                        .HasForeignKey("AnalyzerId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_analyzer_message_analyzer_id");

                    b.Navigation("Analyzer");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabAnalyzerParameterMap", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabAnalyzer", "Analyzer")
                        .WithMany("ParameterMap")
                        .HasForeignKey("AnalyzerId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_analyzer_parameter_map_analyzer_id");

                    b.Navigation("Analyzer");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabAnalyzerService", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabAnalyzer", "Analyzer")
                        .WithMany()
                        .HasForeignKey("AnalyzerId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_analyzer_service_analyzer_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabTestProfile", "Profile")
                        .WithMany()
                        .HasForeignKey("ProfileId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_analyzer_service_profile_id");

                    b.Navigation("Analyzer");

                    b.Navigation("Profile");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabArchiveCell", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabArchiveRack", "Rack")
                        .WithMany("Cells")
                        .HasForeignKey("RackId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_archive_cell_rack_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabOrderSample", "Sample")
                        .WithMany()
                        .HasForeignKey("SampleId")
                        .HasConstraintName("fk_lab_archive_cell_sample_id");

                    b.Navigation("Rack");

                    b.Navigation("Sample");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabCalibration", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabAnalyzer", "Analyzer")
                        .WithMany()
                        .HasForeignKey("AnalyzerId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_calibration_analyzer_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabReagentLot", "ReagentLot")
                        .WithMany()
                        .HasForeignKey("ReagentLotId")
                        .HasConstraintName("fk_lab_calibration_reagent_lot_id");

                    b.Navigation("Analyzer");

                    b.Navigation("ReagentLot");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabCashRegister", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.TnDivision", "Department")
                        .WithMany()
                        .HasForeignKey("DepartmentId")
                        .HasConstraintName("fk_lab_cash_register_department_id");

                    b.Navigation("Department");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabCashShift", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabCashRegister", "Register")
                        .WithMany()
                        .HasForeignKey("RegisterId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_cash_shift_register_id");

                    b.Navigation("Register");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabCourierCheckpoint", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.TnDivision", "Department")
                        .WithMany()
                        .HasForeignKey("DepartmentId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_courier_checkpoint_department_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabSampleLogistics", "Manifest")
                        .WithMany()
                        .HasForeignKey("ManifestId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_courier_checkpoint_manifest_id");

                    b.Navigation("Department");

                    b.Navigation("Manifest");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabCourierRoutePoint", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.TnDivision", "Department")
                        .WithMany()
                        .HasForeignKey("DepartmentId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_courier_route_point_department_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabCourierRoute", "Route")
                        .WithMany("Points")
                        .HasForeignKey("RouteId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_courier_route_point_route_id");

                    b.Navigation("Department");

                    b.Navigation("Route");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabCriticalAlert", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.OrgEmployee", null)
                        .WithMany()
                        .HasForeignKey("DoctorEmployeeId")
                        .HasConstraintName("fk_lab_critical_alert_doctor_employee_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.OrdPatient", null)
                        .WithMany()
                        .HasForeignKey("PatientId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_critical_alert_patient_id");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabCultureOrder", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabOrder", "Order")
                        .WithMany()
                        .HasForeignKey("OrderId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_culture_order_order_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabOrderTest", "OrderTest")
                        .WithMany()
                        .HasForeignKey("OrderTestId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_culture_order_order_test_id");

                    b.Navigation("Order");

                    b.Navigation("OrderTest");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabEhealthSpecimen", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabOrderSample", "Sample")
                        .WithMany()
                        .HasForeignKey("SampleId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_ehealth_specimen_sample_id");

                    b.Navigation("Sample");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabEhealthSubmission", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabOrder", "Order")
                        .WithMany()
                        .HasForeignKey("OrderId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_ehealth_submission_order_id");

                    b.Navigation("Order");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabEmployeeSettings", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.OrgEmployee", "Employee")
                        .WithOne("LabSettings")
                        .HasForeignKey("MedLink.LIS.Api.Data.Entities.LabEmployeeSettings", "EmployeeId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_employee_settings_employee_id");

                    b.Navigation("Employee");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabEucastBreakpoint", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabAntibiotic", "Antibiotic")
                        .WithMany()
                        .HasForeignKey("AntibioticId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_eucast_breakpoint_antibiotic_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabMicroOrganism", "Organism")
                        .WithMany()
                        .HasForeignKey("OrganismId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_eucast_breakpoint_organism_id");

                    b.Navigation("Antibiotic");

                    b.Navigation("Organism");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabFiscalReceipt", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabPayment", "Payment")
                        .WithMany()
                        .HasForeignKey("PaymentId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_fiscal_receipt_payment_id");

                    b.Navigation("Payment");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabInterventionMap", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabEhealthIntervention", "Intervention")
                        .WithMany()
                        .HasForeignKey("InterventionId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_intervention_map_intervention_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabTestProfile", "Profile")
                        .WithMany()
                        .HasForeignKey("ProfileId")
                        .HasConstraintName("fk_lab_intervention_map_profile_id");

                    b.Navigation("Intervention");

                    b.Navigation("Profile");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabInterventionMapTest", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabInterventionMap", "Map")
                        .WithMany("Tests")
                        .HasForeignKey("MapId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_intervention_map_test_map_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabTestDefinition", "Test")
                        .WithMany()
                        .HasForeignKey("TestId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_intervention_map_test_test_id");

                    b.Navigation("Map");

                    b.Navigation("Test");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabInvoice", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabPayer", "Payer")
                        .WithMany()
                        .HasForeignKey("PayerId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_invoice_payer_id");

                    b.Navigation("Payer");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabIsolate", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabCultureOrder", "Culture")
                        .WithMany("Isolates")
                        .HasForeignKey("CultureOrderId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_isolate_culture_order_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabMicroOrganism", "Organism")
                        .WithMany()
                        .HasForeignKey("OrganismId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_isolate_organism_id");

                    b.Navigation("Culture");

                    b.Navigation("Organism");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabOrder", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.TnDivision", "Department")
                        .WithMany()
                        .HasForeignKey("DepartmentId")
                        .HasConstraintName("fk_lab_order_department_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.MisDiagnosticReport", "DiagnosticReport")
                        .WithMany()
                        .HasForeignKey("DiagnosticReportId")
                        .HasConstraintName("fk_lab_order_diagnostic_report_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.OrgEmployee", "Doctor")
                        .WithMany()
                        .HasForeignKey("DoctorId")
                        .HasConstraintName("fk_lab_order_doctor_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.EheIncomingMedicalReferral", "Referral")
                        .WithMany()
                        .HasForeignKey("EhealthReferralId")
                        .HasConstraintName("fk_lab_order_ehealth_referral_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.EhePaperMedicalReferral", "PaperReferral")
                        .WithMany()
                        .HasForeignKey("PaperReferralId")
                        .HasConstraintName("fk_lab_order_paper_referral_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.OrdPatient", "Patient")
                        .WithMany()
                        .HasForeignKey("PatientId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_order_patient_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabPayer", "Payer")
                        .WithMany()
                        .HasForeignKey("PayerId")
                        .HasConstraintName("fk_lab_order_payer_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.OrdRequester", "Requester")
                        .WithMany()
                        .HasForeignKey("RequesterId")
                        .HasConstraintName("fk_lab_order_requester_id");

                    b.Navigation("Department");

                    b.Navigation("DiagnosticReport");

                    b.Navigation("Doctor");

                    b.Navigation("PaperReferral");

                    b.Navigation("Patient");

                    b.Navigation("Payer");

                    b.Navigation("Referral");

                    b.Navigation("Requester");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabOrderAttachment", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabOrder", "Order")
                        .WithMany()
                        .HasForeignKey("OrderId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_order_attachment_order_id");

                    b.Navigation("Order");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabOrderCharge", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabOrder", "Order")
                        .WithMany("Charges")
                        .HasForeignKey("OrderId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_order_charge_order_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabPayer", "Payer")
                        .WithMany()
                        .HasForeignKey("PayerId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_order_charge_payer_id");

                    b.Navigation("Order");

                    b.Navigation("Payer");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabOrderItem", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabEhealthIntervention", "Intervention")
                        .WithMany()
                        .HasForeignKey("InterventionId")
                        .HasConstraintName("fk_lab_order_item_intervention_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabOrder", "Order")
                        .WithMany("Items")
                        .HasForeignKey("OrderId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_order_item_order_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabTestProfile", "Profile")
                        .WithMany()
                        .HasForeignKey("ProfileId")
                        .HasConstraintName("fk_lab_order_item_profile_id");

                    b.Navigation("Intervention");

                    b.Navigation("Order");

                    b.Navigation("Profile");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabOrderItemIndicator", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabOrderItem", "Item")
                        .WithMany("Indicators")
                        .HasForeignKey("ItemId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_order_item_indicator_item_id");

                    b.Navigation("Item");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabOrderSample", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabBiomaterialType", "BiomaterialType")
                        .WithMany()
                        .HasForeignKey("BiomaterialTypeId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_order_sample_biomaterial_type_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabSection", "LabSection")
                        .WithMany()
                        .HasForeignKey("LabSectionId")
                        .HasConstraintName("fk_lab_order_sample_lab_section_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabOrder", "Order")
                        .WithMany("Samples")
                        .HasForeignKey("OrderId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_order_sample_order_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabOrderSample", "ParentSample")
                        .WithMany()
                        .HasForeignKey("ParentSampleId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .HasConstraintName("fk_lab_order_sample_parent_sample_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabTubeType", "TubeType")
                        .WithMany()
                        .HasForeignKey("TubeTypeId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_order_sample_tube_type_id");

                    b.Navigation("BiomaterialType");

                    b.Navigation("LabSection");

                    b.Navigation("Order");

                    b.Navigation("ParentSample");

                    b.Navigation("TubeType");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabOrderTest", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabAnalyzer", "AssignedAnalyzer")
                        .WithMany()
                        .HasForeignKey("AssignedAnalyzerId")
                        .HasConstraintName("fk_lab_order_test_assigned_analyzer_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabOrder", "Order")
                        .WithMany("Tests")
                        .HasForeignKey("OrderId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_order_test_order_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabPerformer", "Performer")
                        .WithMany()
                        .HasForeignKey("PerformerId")
                        .HasConstraintName("fk_lab_order_test_performer_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabTestProfile", "Profile")
                        .WithMany()
                        .HasForeignKey("ProfileId")
                        .HasConstraintName("fk_lab_order_test_profile_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabOrderSample", "Sample")
                        .WithMany()
                        .HasForeignKey("SampleId")
                        .HasConstraintName("fk_lab_order_test_sample_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabTestDefinition", "Test")
                        .WithMany()
                        .HasForeignKey("TestId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_order_test_test_id");

                    b.Navigation("AssignedAnalyzer");

                    b.Navigation("Order");

                    b.Navigation("Performer");

                    b.Navigation("Profile");

                    b.Navigation("Sample");

                    b.Navigation("Test");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPathBlock", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabPathObject", null)
                        .WithMany("Blocks")
                        .HasForeignKey("ObjectId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_path_block_object_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabPathStorageRoom", "Room")
                        .WithMany()
                        .HasForeignKey("RoomId")
                        .HasConstraintName("fk_lab_path_block_room_id");

                    b.Navigation("Room");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPathIhcResult", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabPathReport", null)
                        .WithMany("Ihc")
                        .HasForeignKey("ReportId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_path_ihc_result_report_id");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPathReferral", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.OrgEmployee", "Assistant")
                        .WithMany()
                        .HasForeignKey("AssistantId")
                        .HasConstraintName("fk_lab_path_referral_assistant_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabOrder", "Order")
                        .WithMany()
                        .HasForeignKey("OrderId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_path_referral_order_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.OrgEmployee", "Pathologist")
                        .WithMany()
                        .HasForeignKey("PathologistId")
                        .HasConstraintName("fk_lab_path_referral_pathologist_id");

                    b.Navigation("Assistant");

                    b.Navigation("Order");

                    b.Navigation("Pathologist");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPathSendOut", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabPerformer", "Performer")
                        .WithMany()
                        .HasForeignKey("PerformerId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_path_sendout_performer_id");

                    b.Navigation("Performer");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPathSlide", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabPathBlock", null)
                        .WithMany("Slides")
                        .HasForeignKey("BlockId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_path_slide_block_id");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPatientConsent", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.OrdPatient", null)
                        .WithMany()
                        .HasForeignKey("PatientId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_patient_consent_patient_id");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPatientMerge", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.OrdPatient", null)
                        .WithMany()
                        .HasForeignKey("SourcePatientId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_patient_merge_source_patient_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.OrdPatient", null)
                        .WithMany()
                        .HasForeignKey("TargetPatientId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_patient_merge_target_patient_id");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPatientNotification", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.OrgEmployee", null)
                        .WithMany()
                        .HasForeignKey("RecipientEmployeeId")
                        .HasConstraintName("fk_lab_patient_notification_recipient_employee_id");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPayer", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabPriceList", "PriceList")
                        .WithMany()
                        .HasForeignKey("PriceListId")
                        .HasConstraintName("fk_lab_payer_price_list_id");

                    b.Navigation("PriceList");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPayment", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabOrder", "Order")
                        .WithMany()
                        .HasForeignKey("OrderId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_payment_order_id");

                    b.Navigation("Order");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPerformer", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.TnDivision", null)
                        .WithMany()
                        .HasForeignKey("DepartmentId")
                        .OnDelete(DeleteBehavior.SetNull)
                        .HasConstraintName("fk_lab_performer_department_id");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPerformerEvaluation", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabPerformer", "Performer")
                        .WithMany()
                        .HasForeignKey("PerformerId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_performer_evaluation_performer_id");

                    b.Navigation("Performer");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPerformerInvoice", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabPerformer", "Performer")
                        .WithMany()
                        .HasForeignKey("PerformerId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_performer_invoice_performer_id");

                    b.Navigation("Performer");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPerformerInvoiceLine", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabPerformerInvoice", "Invoice")
                        .WithMany()
                        .HasForeignKey("InvoiceId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_performer_invoice_line_invoice_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabSendOutItem", "SendOutItem")
                        .WithMany()
                        .HasForeignKey("SendOutItemId")
                        .HasConstraintName("fk_lab_performer_invoice_line_send_out_item_id");

                    b.Navigation("Invoice");

                    b.Navigation("SendOutItem");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPerformerTest", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabPerformer", "Performer")
                        .WithMany("Tests")
                        .HasForeignKey("PerformerId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_performer_test_performer_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabTestDefinition", "Test")
                        .WithMany()
                        .HasForeignKey("TestId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_performer_test_test_id");

                    b.Navigation("Performer");

                    b.Navigation("Test");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPreauth", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.OrdPatient", "Patient")
                        .WithMany()
                        .HasForeignKey("PatientId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_preauth_patient_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.OrdPatientInsurance", "PatientInsurance")
                        .WithMany()
                        .HasForeignKey("PatientInsuranceId")
                        .HasConstraintName("fk_lab_preauth_patient_insurance_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabPayer", "Payer")
                        .WithMany()
                        .HasForeignKey("PayerId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_preauth_payer_id");

                    b.Navigation("Patient");

                    b.Navigation("PatientInsurance");

                    b.Navigation("Payer");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPreauthItem", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabPreauth", "Preauth")
                        .WithMany()
                        .HasForeignKey("PreauthId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_preauth_item_preauth_id");

                    b.Navigation("Preauth");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPriceListItem", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabPriceList", "PriceList")
                        .WithMany("Items")
                        .HasForeignKey("PriceListId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_price_list_item_price_list_id");

                    b.Navigation("PriceList");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPricePackage", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabPriceList", "PriceList")
                        .WithMany("Packages")
                        .HasForeignKey("PriceListId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_price_package_price_list_id");

                    b.Navigation("PriceList");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabQcMaterial", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabAnalyzer", "Analyzer")
                        .WithMany()
                        .HasForeignKey("AnalyzerId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_qc_material_analyzer_id");

                    b.Navigation("Analyzer");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabQcResult", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabQcMaterial", "Material")
                        .WithMany()
                        .HasForeignKey("QcMaterialId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_qc_result_qc_material_id");

                    b.Navigation("Material");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabQcTarget", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabQcMaterial", "Material")
                        .WithMany("Targets")
                        .HasForeignKey("QcMaterialId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_qc_target_qc_material_id");

                    b.Navigation("Material");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabQueueTicket", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.OrdPatient", "Patient")
                        .WithMany()
                        .HasForeignKey("PatientId")
                        .HasConstraintName("fk_lab_queue_ticket_patient_id");

                    b.Navigation("Patient");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabReagentConsumption", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabReagentLot", "Lot")
                        .WithMany()
                        .HasForeignKey("LotId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_reagent_consumption_lot_id");

                    b.Navigation("Lot");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabReagentLot", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabAnalyzer", "Analyzer")
                        .WithMany()
                        .HasForeignKey("AnalyzerId")
                        .HasConstraintName("fk_lab_reagent_lot_analyzer_id");

                    b.Navigation("Analyzer");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabReportArchive", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabOrder", "Order")
                        .WithMany()
                        .HasForeignKey("OrderId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_report_archive_order_id");

                    b.Navigation("Order");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabReportConclusion", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.OrgEmployee", null)
                        .WithMany()
                        .HasForeignKey("InterpreterEmployeeId")
                        .HasConstraintName("fk_lab_report_conclusion_interpreter_employee_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabOrder", null)
                        .WithMany()
                        .HasForeignKey("OrderId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_report_conclusion_order_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.OrgEmployee", null)
                        .WithMany()
                        .HasForeignKey("PerformerEmployeeId")
                        .HasConstraintName("fk_lab_report_conclusion_performer_employee_id");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabReportRun", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.OrdPatient", null)
                        .WithMany()
                        .HasForeignKey("PatientId")
                        .HasConstraintName("fk_lab_report_run_patient_id");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabResultAttempt", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabOrderTest", "OrderTest")
                        .WithMany()
                        .HasForeignKey("OrderTestId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_result_attempt_order_test_id");

                    b.Navigation("OrderTest");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabSampleLogistics", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.TnDivision", "DestinationDepartment")
                        .WithMany()
                        .HasForeignKey("DestinationDepartmentId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_sample_logistics_destination_department_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.TnDivision", "OriginDepartment")
                        .WithMany()
                        .HasForeignKey("OriginDepartmentId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_sample_logistics_origin_department_id");

                    b.Navigation("DestinationDepartment");

                    b.Navigation("OriginDepartment");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabSampleLogisticsItem", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabSampleLogistics", "Logistics")
                        .WithMany("Items")
                        .HasForeignKey("LogisticsId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_sample_logistics_item_logistics_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabOrderSample", "Sample")
                        .WithMany()
                        .HasForeignKey("SampleId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_sample_logistics_item_sample_id");

                    b.Navigation("Logistics");

                    b.Navigation("Sample");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabSampleStageEvent", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabOrderSample", "Sample")
                        .WithMany()
                        .HasForeignKey("SampleId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_sample_stage_event_sample_id");

                    b.Navigation("Sample");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabSection", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.TnDivision", "Department")
                        .WithMany()
                        .HasForeignKey("DepartmentId")
                        .HasConstraintName("fk_lab_section_department_id");

                    b.Navigation("Department");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabSectionJournalEntry", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabSection", "Section")
                        .WithMany()
                        .HasForeignKey("LabSectionId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_section_journal_entry_lab_section_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabOrder", "Order")
                        .WithMany()
                        .HasForeignKey("OrderId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_section_journal_entry_order_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabOrderSample", "Sample")
                        .WithMany()
                        .HasForeignKey("SampleId")
                        .HasConstraintName("fk_lab_section_journal_entry_sample_id");

                    b.Navigation("Order");

                    b.Navigation("Sample");

                    b.Navigation("Section");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabSendOut", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabPerformer", "Performer")
                        .WithMany()
                        .HasForeignKey("PerformerId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_send_out_performer_id");

                    b.Navigation("Performer");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabSendOutItem", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabOrderTest", "OrderTest")
                        .WithMany()
                        .HasForeignKey("OrderTestId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_send_out_item_order_test_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabOrderSample", "Sample")
                        .WithMany()
                        .HasForeignKey("SampleId")
                        .HasConstraintName("fk_lab_send_out_item_sample_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabSendOut", "SendOut")
                        .WithMany("Items")
                        .HasForeignKey("SendOutId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_send_out_item_send_out_id");

                    b.Navigation("OrderTest");

                    b.Navigation("Sample");

                    b.Navigation("SendOut");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabSettings", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.OrgEmployee", null)
                        .WithMany()
                        .HasForeignKey("CriticalEscalationEmployeeId")
                        .HasConstraintName("fk_lab_settings_critical_escalation_employee_id");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabSopAcknowledgement", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.OrgEmployee", null)
                        .WithMany()
                        .HasForeignKey("EmployeeId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_sop_acknowledgement_employee_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabSop", null)
                        .WithMany()
                        .HasForeignKey("SopId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_sop_acknowledgement_sop_id");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabStaffCompetency", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.OrgEmployee", null)
                        .WithMany()
                        .HasForeignKey("EmployeeId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_staff_competency_employee_id");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabStatDaily", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.TnDivision", "Department")
                        .WithMany()
                        .HasForeignKey("DepartmentId")
                        .HasConstraintName("fk_lab_stat_daily_department_id");

                    b.Navigation("Department");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabSusceptibilityResult", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabAntibiotic", "Antibiotic")
                        .WithMany()
                        .HasForeignKey("AntibioticId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_susceptibility_result_antibiotic_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabIsolate", "Isolate")
                        .WithMany("Susceptibilities")
                        .HasForeignKey("IsolateId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_susceptibility_result_isolate_id");

                    b.Navigation("Antibiotic");

                    b.Navigation("Isolate");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabTestDefinition", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabBiomaterialType", "BiomaterialType")
                        .WithMany()
                        .HasForeignKey("BiomaterialTypeId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_test_definition_biomaterial_type_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabSection", "LabSection")
                        .WithMany()
                        .HasForeignKey("LabSectionId")
                        .HasConstraintName("fk_lab_test_definition_lab_section_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabMethodType", "Method")
                        .WithMany()
                        .HasForeignKey("MethodId")
                        .HasConstraintName("fk_lab_test_definition_method_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabTubeType", "TubeType")
                        .WithMany()
                        .HasForeignKey("TubeTypeId")
                        .HasConstraintName("fk_lab_test_definition_tube_type_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabUnit", null)
                        .WithMany()
                        .HasForeignKey("UnitId")
                        .HasConstraintName("fk_lab_test_definition_unit_id");

                    b.Navigation("BiomaterialType");

                    b.Navigation("LabSection");

                    b.Navigation("Method");

                    b.Navigation("TubeType");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabTestProfile", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.EheServiceCatalogService", "EhealthService")
                        .WithMany()
                        .HasForeignKey("EhealthServiceCatalogServiceId")
                        .HasConstraintName("fk_lab_test_profile_ehealth_service_catalog_service_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.OrgOrganizationService", "OrganizationService")
                        .WithMany()
                        .HasForeignKey("OrganizationServiceId")
                        .HasConstraintName("fk_lab_test_profile_organization_service_id");

                    b.Navigation("EhealthService");

                    b.Navigation("OrganizationService");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabTestProfileItem", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabTestProfile", "Profile")
                        .WithMany("Items")
                        .HasForeignKey("ProfileId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_test_profile_item_profile_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabTestDefinition", "Test")
                        .WithMany()
                        .HasForeignKey("TestId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_test_profile_item_test_id");

                    b.Navigation("Profile");

                    b.Navigation("Test");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabTestResult", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabAnalyzer", "Analyzer")
                        .WithMany()
                        .HasForeignKey("AnalyzerId")
                        .HasConstraintName("fk_lab_test_result_analyzer_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabOrderTest", "OrderTest")
                        .WithOne("Result")
                        .HasForeignKey("MedLink.LIS.Api.Data.Entities.LabTestResult", "OrderTestId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_test_result_order_test_id");

                    b.Navigation("Analyzer");

                    b.Navigation("OrderTest");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabTransportContainer", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.TnDivision", "DestinationDepartment")
                        .WithMany()
                        .HasForeignKey("DestinationDepartmentId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_transport_container_destination_department_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabSampleLogistics", "Manifest")
                        .WithMany()
                        .HasForeignKey("ManifestId")
                        .OnDelete(DeleteBehavior.SetNull)
                        .HasConstraintName("fk_lab_transport_container_manifest_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.TnDivision", "OriginDepartment")
                        .WithMany()
                        .HasForeignKey("OriginDepartmentId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_transport_container_origin_department_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabTransportContainerType", "Type")
                        .WithMany()
                        .HasForeignKey("TypeId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("fk_lab_transport_container_type_id");

                    b.Navigation("DestinationDepartment");

                    b.Navigation("Manifest");

                    b.Navigation("OriginDepartment");

                    b.Navigation("Type");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabTransportContainerEvent", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabTransportContainer", "Container")
                        .WithMany()
                        .HasForeignKey("ContainerId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_transport_container_event_container_id");

                    b.Navigation("Container");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabTransportContainerItem", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabTransportContainer", "Container")
                        .WithMany("Items")
                        .HasForeignKey("ContainerId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_transport_container_item_container_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabOrderSample", "Sample")
                        .WithMany()
                        .HasForeignKey("SampleId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_lab_transport_container_item_sample_id");

                    b.Navigation("Container");

                    b.Navigation("Sample");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabUnitConversion", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabUnit", "FromUnit")
                        .WithMany()
                        .HasForeignKey("FromUnitId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("fk_lab_unit_conversion_from_unit_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabUnit", "ToUnit")
                        .WithMany()
                        .HasForeignKey("ToUnitId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("fk_lab_unit_conversion_to_unit_id");

                    b.Navigation("FromUnit");

                    b.Navigation("ToUnit");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.MisPatientInsurance", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.OrdPatient", "PatientCard")
                        .WithMany()
                        .HasForeignKey("PatientCardId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_mis_patient_insurance_patient_card_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabPayer", "Payer")
                        .WithMany()
                        .HasForeignKey("PayerId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_mis_patient_insurance_payer_id");

                    b.Navigation("PatientCard");

                    b.Navigation("Payer");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.OrdOrderIdentifier", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabOrder", "Order")
                        .WithMany()
                        .HasForeignKey("OrderId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_ord_order_identifier_order_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.TnTenant", null)
                        .WithMany()
                        .HasForeignKey("TenantId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("fk_ord_order_identifier_tenant_id");

                    b.Navigation("Order");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.OrdPatient", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.TnTenant", null)
                        .WithMany()
                        .HasForeignKey("TenantId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("fk_ord_patient_tenant_id");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.OrdPatientIdentifier", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.OrdPatient", "Patient")
                        .WithMany("Identifiers")
                        .HasForeignKey("PatientId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_ord_patient_identifier_patient_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.TnTenant", null)
                        .WithMany()
                        .HasForeignKey("TenantId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("fk_ord_patient_identifier_tenant_id");

                    b.Navigation("Patient");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.OrdPatientInsurance", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.OrdPatient", "PatientCard")
                        .WithMany()
                        .HasForeignKey("PatientCardId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_ord_patient_insurance_patient_card_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.LabPayer", "Payer")
                        .WithMany()
                        .HasForeignKey("PayerId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_ord_patient_insurance_payer_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.TnTenant", null)
                        .WithMany()
                        .HasForeignKey("TenantId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("fk_ord_patient_insurance_tenant_id");

                    b.Navigation("PatientCard");

                    b.Navigation("Payer");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.OrdRequester", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.TnTenant", null)
                        .WithMany()
                        .HasForeignKey("TenantId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("fk_ord_requester_tenant_id");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.OrgEmployee", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.TnDivision", "Department")
                        .WithMany()
                        .HasForeignKey("DepartmentId")
                        .HasConstraintName("fk_org_employee_department_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.IdMembership", "Membership")
                        .WithMany()
                        .HasForeignKey("MembershipId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("fk_org_employee_membership_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.CmnPerson", "Person")
                        .WithMany()
                        .HasForeignKey("PersonId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_org_employee_person_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.CmnEnumRecord", "PositionType")
                        .WithMany()
                        .HasForeignKey("PositionTypeId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_org_employee_position_type_id");

                    b.Navigation("Department");

                    b.Navigation("Membership");

                    b.Navigation("Person");

                    b.Navigation("PositionType");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.TnDivision", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.CmnEnumRecord", "DepartmentType")
                        .WithMany()
                        .HasForeignKey("DepartmentTypeId")
                        .HasConstraintName("fk_tn_division_department_type_id");

                    b.HasOne("MedLink.LIS.Api.Data.Entities.TnTenant", null)
                        .WithMany()
                        .HasForeignKey("TenantId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("fk_tn_division_tenant_id");

                    b.Navigation("DepartmentType");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.TnRequisites", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.TnTenant", null)
                        .WithOne()
                        .HasForeignKey("MedLink.LIS.Api.Data.Entities.TnRequisites", "TenantId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_tn_requisites_tenant_id");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.TnSequence", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.TnTenant", null)
                        .WithMany()
                        .HasForeignKey("TenantId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_tn_sequence_tenant_id");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.TnSettings", b =>
                {
                    b.HasOne("MedLink.LIS.Api.Data.Entities.TnTenant", null)
                        .WithOne()
                        .HasForeignKey("MedLink.LIS.Api.Data.Entities.TnSettings", "TenantId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("fk_tn_settings_tenant_id");
                });

            modelBuilder.Entity("Core.Security.Models.OperationRight", b =>
                {
                    b.Navigation("Profiles");

                    b.Navigation("Roles");
                });

            modelBuilder.Entity("Core.Security.Models.Profile", b =>
                {
                    b.Navigation("OperationRights");

                    b.Navigation("Rights");

                    b.Navigation("Roles");

                    b.Navigation("RowLevelRights");
                });

            modelBuilder.Entity("Core.Security.Models.Right", b =>
                {
                    b.Navigation("FieldRights");

                    b.Navigation("Profiles");

                    b.Navigation("Roles");
                });

            modelBuilder.Entity("Core.Security.Models.Role", b =>
                {
                    b.Navigation("OperationRights");

                    b.Navigation("Profiles");

                    b.Navigation("Rights");
                });

            modelBuilder.Entity("Core.Security.Models.RowLevelRight", b =>
                {
                    b.Navigation("RowLevelSecurityObjects");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabAnalyzer", b =>
                {
                    b.Navigation("ParameterMap");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabArchiveRack", b =>
                {
                    b.Navigation("Cells");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabConnectorInstallation", b =>
                {
                    b.Navigation("Analyzers");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabCourierRoute", b =>
                {
                    b.Navigation("Points");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabCultureOrder", b =>
                {
                    b.Navigation("Isolates");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabInterventionMap", b =>
                {
                    b.Navigation("Tests");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabIsolate", b =>
                {
                    b.Navigation("Susceptibilities");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabOrder", b =>
                {
                    b.Navigation("Charges");

                    b.Navigation("Items");

                    b.Navigation("Samples");

                    b.Navigation("Tests");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabOrderItem", b =>
                {
                    b.Navigation("Indicators");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabOrderTest", b =>
                {
                    b.Navigation("Result");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPathBlock", b =>
                {
                    b.Navigation("Slides");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPathObject", b =>
                {
                    b.Navigation("Blocks");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPathReport", b =>
                {
                    b.Navigation("Ihc");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPerformer", b =>
                {
                    b.Navigation("Tests");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabPriceList", b =>
                {
                    b.Navigation("Items");

                    b.Navigation("Packages");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabQcMaterial", b =>
                {
                    b.Navigation("Targets");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabSampleLogistics", b =>
                {
                    b.Navigation("Items");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabSendOut", b =>
                {
                    b.Navigation("Items");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabTestProfile", b =>
                {
                    b.Navigation("Items");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.LabTransportContainer", b =>
                {
                    b.Navigation("Items");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.OrdPatient", b =>
                {
                    b.Navigation("Identifiers");
                });

            modelBuilder.Entity("MedLink.LIS.Api.Data.Entities.OrgEmployee", b =>
                {
                    b.Navigation("LabSettings");
                });
#pragma warning restore 612, 618
        }
    }
}
