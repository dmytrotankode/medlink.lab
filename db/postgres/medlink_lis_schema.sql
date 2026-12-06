-- =============================================================================
-- MedLink LIS — схема модуля «Лабораторія» для PostgreSQL (evomis). Згенеровано з EF-моделі ЛІС.
-- Дата генерації: 2026-12-06. Не редагувати вручну — перегенерувати: --export-pg-ddl.
-- [MedLink]  — таблиця evomis, не створюється (наведено колонки, які використовує ЛІС).
-- [MedLink+] — колонки, які ЛІС додає до таблиці evomis.
-- [ЛІС]      — таблиця модуля, створюється цим скриптом.
-- [MedLink-new] — нова загальна сутність МІС (пропонується до ядра MedLink), створюється цим скриптом.
-- =============================================================================
BEGIN;

-- ----------------------------------------------------------------------------- [MedLink]
-- [MedLink] cmn_enum_record: id, caption, code, created_by, created_on, enum_type, modified_by, modified_on, parent_id, record_state, value_type
-- [MedLink] cmn_person: id, birthday, caption, created_by, created_on, description, email, gender_id, ipn, last_name, location, middle_name, modified_by, modified_on, name, no_ipn, phone, record_state, subscribed_to_notifications, user_id
-- [MedLink] ehe_incoming_medical_referral: id, caption, complete_date_in_ehealth, completed_with_item_entity_id, completed_with_item_entity_name, created_by, created_on, ehealth_id, ehealth_patient_id, ehealth_program_id, ehealth_status, expiration_date, last_synced_at, medical_referral_category_id, medical_service_program_id, modified_by, modified_on, patient_card_id, patient_instruction, patient_short_name, priority_id, processing_status_in_ehealth_id, quantity_issued, quantity_remaining, record_state, ref_number, reg_date, requester_id, service_catalog_service_id, status_id, take_in_work_date, tenant_id, used_in_ehealth
-- [MedLink] ehe_medical_referral_category: id, code, created_by, created_on, ehealth_code, is_used_in_ehealth, modified_by, modified_on, name, record_state, tenant_id
-- [MedLink] ehe_outbox: id, attempts, created_by, created_on, done_at, entity_id, error_code, idempotency_key, job_id, kind, last_error, locked_by, locked_until, modified_by, modified_on, next_attempt_at, order_id, payload, poll_attempts, record_state, status, tenant_id, updated_at
-- [MedLink] ehe_paper_medical_referral: id, caption, created_by, created_on, description, modified_by, modified_on, patient_card_id, processed_date, record_state, ref_number, reg_date, requester_employee_name, requester_legal_entity_edrpou, requester_legal_entity_name, status, tenant_id
-- [MedLink] ehe_service_catalog_service: id, caption, code, created_by, created_on, ehealth_id, inserted_at_in_ehealth, is_active, is_composition, medical_referral_category_id, modified_by, modified_on, name, record_state, request_allowed
-- [MedLink] mis_diagnostic_report: id, caption, comment, created_by, created_on, description, diagnostic_report_category_id, division_id, document_type_id, effective_date_time_end, effective_date_time_start, ehealth_id, ehealth_incoming_medical_referral_id, ehealth_service_catalog_service_id, is_performer_string, is_primary_source, issued_at, legal_entity_id, modified_by, modified_on, patient_card_id, performer_id, performer_string, record_state, recorded_by_id, reg_date, reg_number, status, tenant_id
-- [MedLink] mis_patient_insurance: id, created_by, created_on, is_active, modified_by, modified_on, note, patient_card_id, payer_id, policy_number, record_state, tenant_id, valid_from, valid_to
-- [MedLink] org_department: id, caption, category, code, created_by, created_on, department_type_id, description, full_name, location, modified_by, modified_on, organization_id, parent_id, record_state, zip_code
-- [MedLink] org_employee: id, caption, created_by, created_on, department_id, department_section_id, has_schedule_with_partner, membership_id, modified_by, modified_on, organization_id, person_id, position_type_id, record_state, tenant_id, working_start_date
-- [MedLink] org_organization: id, allows_operating_without_ehealth, caption, category, code, created_by, created_on, description, full_name, modified_by, modified_on, parent_id, record_state
-- [MedLink] org_organization_service: id, caption, duration, price, profile_id, tenant_id
-- [MedLink] sys_application_row_level_right: id, caption, created_by, created_on, entity_name, hierarchy_field_name, is_active, is_hierarchical, modified_by, modified_on, record_state
-- [MedLink] sys_application_setting: id, caption, created_by, created_on, is_enabled, modified_by, modified_on, name, record_state, type, type_name, value
-- [MedLink] sys_field_right: id, access_level, caption, created_by, created_on, field_name, modified_by, modified_on, record_state, right_id
-- [MedLink] sys_operation_right: id, access_level, caption, created_by, created_on, is_active, modified_by, modified_on, operation_name, record_state
-- [MedLink] sys_profile: id, caption, created_by, created_on, is_active, modified_by, modified_on, record_state, type_id
-- [MedLink] sys_profile_operation_right: id, created_by, created_on, modified_by, modified_on, operation_right_id, profile_id, record_state
-- [MedLink] sys_profile_right: id, created_by, created_on, modified_by, modified_on, profile_id, record_state, right_id
-- [MedLink] sys_profile_role: id, created_by, created_on, modified_by, modified_on, profile_id, record_state, role_id
-- [MedLink] sys_right: id, caption, created_by, created_on, entity_access_level, entity_name, is_active, modified_by, modified_on, record_state
-- [MedLink] sys_role: id, caption, created_by, created_on, is_active, modified_by, modified_on, record_state
-- [MedLink] sys_role_operation_right: id, created_by, created_on, modified_by, modified_on, operation_right_id, record_state, role_id
-- [MedLink] sys_role_right: id, created_by, created_on, modified_by, modified_on, record_state, right_id, role_id
-- [MedLink] sys_row_level_right: id, access_type, caption, created_by, created_on, entity_name, main_entity_name, modified_by, modified_on, profile_id, record_state
-- [MedLink] sys_row_level_security_object: id, created_by, created_on, entity_id, modified_by, modified_on, record_state, row_level_right_id
-- [MedLink] sys_user_default_value: id, created_by, created_on, entity_name, modified_by, modified_on, record_state, user_id, value_id
-- [MedLink] sys_user_profile: id, created_by, created_on, modified_by, modified_on, profile_id, record_state, user_id

-- [ЛІС] cdn_employee_speciality (CdnEmployeeSpeciality)
CREATE TABLE IF NOT EXISTS cdn_employee_speciality (
    id uuid NOT NULL,
    caption text,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    employee_id uuid NOT NULL,
    is_main_speciality boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    speciality_id uuid NOT NULL,
    CONSTRAINT pk_cdn_employee_speciality PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_cdn_employee_speciality_employee_id ON cdn_employee_speciality (employee_id);
CREATE INDEX IF NOT EXISTS ix_cdn_employee_speciality_speciality_id ON cdn_employee_speciality (speciality_id);

-- [ЛІС] cdn_speciality (CdnSpeciality)
CREATE TABLE IF NOT EXISTS cdn_speciality (
    id uuid NOT NULL,
    caption text,
    code text,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    description text,
    for_telemedicine boolean NOT NULL,
    gender integer NOT NULL,
    maturity integer NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    parent_id uuid,
    record_state integer NOT NULL DEFAULT 2,
    CONSTRAINT pk_cdn_speciality PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_cdn_speciality_parent_id ON cdn_speciality (parent_id);

-- [ЛІС] cdn_speciality_ehealth_evomis_map (CdnSpecialityEhealthEvomisMap)
CREATE TABLE IF NOT EXISTS cdn_speciality_ehealth_evomis_map (
    id uuid NOT NULL,
    caption text,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    ehealth_speciality_id uuid NOT NULL,
    evo_speciality_id uuid NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    CONSTRAINT pk_cdn_speciality_ehealth_evomis_map PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_cdn_speciality_ehealth_evomis_map_ehealth_speciality_id ON cdn_speciality_ehealth_evomis_map (ehealth_speciality_id);
CREATE INDEX IF NOT EXISTS ix_cdn_speciality_ehealth_evomis_map_evo_speciality_id ON cdn_speciality_ehealth_evomis_map (evo_speciality_id);

-- [ЛІС] dct_icdo (LabIcdo)
CREATE TABLE IF NOT EXISTS dct_icdo (
    id uuid NOT NULL,
    axis varchar(8) NOT NULL,
    code varchar(16) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    version varchar(16) NOT NULL,
    CONSTRAINT pk_dct_icdo PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_dct_icdo_tenant_id_axis_code ON dct_icdo (tenant_id, axis, code);

-- [ЛІС] ehd_accreditation (EhdAccreditation)
CREATE TABLE IF NOT EXISTS ehd_accreditation (
    id uuid NOT NULL,
    caption text,
    category_code text,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    expiry_date timestamp without time zone,
    issued_date timestamp without time zone,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_date timestamp without time zone,
    order_no text,
    organization_id uuid NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    CONSTRAINT pk_ehd_accreditation PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_ehd_accreditation_organization_id ON ehd_accreditation (organization_id);

-- [ЛІС] ehd_address (EhdAddress)
CREATE TABLE IF NOT EXISTS ehd_address (
    id uuid NOT NULL,
    apartment text,
    area text,
    area_id text,
    building text,
    caption text,
    country_code text,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    entity_id varchar(64),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    organization_id uuid NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    region text,
    region_id text,
    settlement text,
    settlement_id text,
    settlement_type_code text,
    street text,
    street_id text,
    street_type_code text,
    type_code text,
    zip text,
    CONSTRAINT pk_ehd_address PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_ehd_address_organization_id ON ehd_address (organization_id);

-- [ЛІС] ehd_archive (EhdArchive)
CREATE TABLE IF NOT EXISTS ehd_archive (
    id uuid NOT NULL,
    caption text,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    date timestamp without time zone,
    entity_id varchar(64),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    organization_id uuid NOT NULL,
    place text,
    record_state integer NOT NULL DEFAULT 2,
    CONSTRAINT pk_ehd_archive PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_ehd_archive_organization_id ON ehd_archive (organization_id);

-- [ЛІС] ehd_dictionary (EhdDictionary)
CREATE TABLE IF NOT EXISTS ehd_dictionary (
    id uuid NOT NULL,
    caption text,
    code text,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    hidden boolean NOT NULL,
    is_active boolean NOT NULL,
    is_own boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name text,
    record_state integer NOT NULL DEFAULT 2,
    value text,
    CONSTRAINT pk_ehd_dictionary PRIMARY KEY (id)
);

-- [ЛІС] ehd_division (EhdDivision)
CREATE TABLE IF NOT EXISTS ehd_division (
    id uuid NOT NULL,
    caption text,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    department_id uuid NOT NULL,
    discriminator text,
    ehealth_id uuid,
    email text,
    external_id text,
    is_fully_synced boolean NOT NULL,
    is_synced_with_ehealth boolean NOT NULL,
    legal_entity_id uuid,
    location_latitude numeric(18,2) NOT NULL,
    location_longitude numeric(18,2) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name text,
    organization_id uuid NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    status integer NOT NULL,
    type_code text,
    CONSTRAINT pk_ehd_division PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_ehd_division_department_id ON ehd_division (department_id);
CREATE INDEX IF NOT EXISTS ix_ehd_division_organization_id ON ehd_division (organization_id);

-- [ЛІС] ehd_document (EhdDocument)
CREATE TABLE IF NOT EXISTS ehd_document (
    id uuid NOT NULL,
    caption text,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    entity_id varchar(64),
    issued_at timestamp without time zone,
    issued_by text,
    issuing_country varchar(2),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    number text,
    organization_id uuid NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    type_code text,
    CONSTRAINT pk_ehd_document PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_ehd_document_organization_id ON ehd_document (organization_id);

-- [ЛІС] ehd_employee (EhdEmployee)
CREATE TABLE IF NOT EXISTS ehd_employee (
    id uuid NOT NULL,
    caption text,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    division_id uuid,
    ehealth_id uuid,
    ehealth_party_id uuid,
    ehealth_request_id uuid,
    ehealth_updated_at timestamp without time zone,
    employee_id uuid NOT NULL,
    employee_type_code text,
    end_date timestamp without time zone,
    is_fully_synced boolean NOT NULL,
    is_synced_with_ehealth boolean NOT NULL,
    legal_entity_id uuid,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    organization_id uuid NOT NULL,
    party_id uuid NOT NULL,
    position_code text,
    record_state integer NOT NULL DEFAULT 2,
    request_status integer NOT NULL,
    start_date timestamp without time zone,
    status integer NOT NULL,
    CONSTRAINT pk_ehd_employee PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_ehd_employee_employee_id ON ehd_employee (employee_id);
CREATE INDEX IF NOT EXISTS ix_ehd_employee_organization_id ON ehd_employee (organization_id);

-- [ЛІС] ehd_employee_health_care_service (EhdEmployeeHealthCareService)
CREATE TABLE IF NOT EXISTS ehd_employee_health_care_service (
    id uuid NOT NULL,
    caption text,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    ehealth_id uuid,
    employee_id uuid NOT NULL,
    end_date timestamp without time zone,
    health_care_service_id uuid NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    start_date timestamp without time zone,
    status_id uuid NOT NULL,
    CONSTRAINT pk_ehd_employee_health_care_service PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_ehd_employee_health_care_service_employee_id ON ehd_employee_health_care_service (employee_id);
CREATE INDEX IF NOT EXISTS ix_ehd_employee_health_care_service_health_care_service_id ON ehd_employee_health_care_service (health_care_service_id);

-- [ЛІС] ehd_employee_profile (EhdEmployeeProfile)
CREATE TABLE IF NOT EXISTS ehd_employee_profile (
    id uuid NOT NULL,
    caption text,
    code varchar(64) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    ehealth_type varchar(64),
    employee_id uuid NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    organization_id uuid NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    CONSTRAINT pk_ehd_employee_profile PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_ehd_employee_profile_employee_id ON ehd_employee_profile (employee_id);
CREATE INDEX IF NOT EXISTS ix_ehd_employee_profile_organization_id ON ehd_employee_profile (organization_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_ehd_employee_profile_organization_id_employee_id_code ON ehd_employee_profile (organization_id, employee_id, code);

-- [ЛІС] ehd_health_care_service (EhdHealthCareService)
CREATE TABLE IF NOT EXISTS ehd_health_care_service (
    id uuid NOT NULL,
    caption text,
    category_code text,
    comment text,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    ehealth_id uuid,
    is_active boolean NOT NULL,
    is_synced_with_ehealth boolean NOT NULL,
    license_id uuid,
    licensed_status text,
    licensed_unit_id uuid NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    organization_id uuid NOT NULL,
    providing_condition_id uuid NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    speciality_type_id uuid NOT NULL,
    status integer NOT NULL,
    type_code text,
    CONSTRAINT pk_ehd_health_care_service PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_ehd_health_care_service_organization_id ON ehd_health_care_service (organization_id);

-- [ЛІС] ehd_license (EhdLicense)
CREATE TABLE IF NOT EXISTS ehd_license (
    id uuid NOT NULL,
    active_from_date timestamp without time zone,
    caption text,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    entity_id varchar(64),
    expiry_date timestamp without time zone,
    is_primary boolean NOT NULL,
    issued_by text,
    issued_date timestamp without time zone,
    license_number text,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_no text,
    organization_id uuid NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    type_code text,
    what_licensed text,
    CONSTRAINT pk_ehd_license PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_ehd_license_organization_id ON ehd_license (organization_id);

-- [ЛІС] ehd_organization (EhdOrganization)
CREATE TABLE IF NOT EXISTS ehd_organization (
    id uuid NOT NULL,
    accreditation_id uuid,
    beneficiary text,
    caption text,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    edrpou text,
    ehealth_id uuid,
    email text,
    employee_request_id uuid,
    is_updated_data_in_ehealth boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    no_tax_id boolean NOT NULL,
    organization_id uuid NOT NULL,
    owner_id uuid NOT NULL,
    public_offer_consent boolean NOT NULL,
    public_offer_consent_text text,
    receiver_funds_code text,
    record_state integer NOT NULL DEFAULT 2,
    security_client_id uuid,
    security_redirect_uri text,
    status integer NOT NULL,
    type_code text,
    website text,
    CONSTRAINT pk_ehd_organization PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_ehd_organization_accreditation_id ON ehd_organization (accreditation_id);
CREATE INDEX IF NOT EXISTS ix_ehd_organization_organization_id ON ehd_organization (organization_id);
CREATE INDEX IF NOT EXISTS ix_ehd_organization_owner_id ON ehd_organization (owner_id);

-- [ЛІС] ehd_person (EhdPerson)
CREATE TABLE IF NOT EXISTS ehd_person (
    id uuid NOT NULL,
    birth_date timestamp without time zone,
    caption text,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    discriminator text,
    ehealth_id uuid,
    email varchar(129),
    email_verified boolean NOT NULL,
    entity_id varchar(64),
    first_name varchar(100),
    gender_code varchar(10),
    last_name varchar(100),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    no_tax_id boolean,
    organization_id uuid NOT NULL,
    person_request_status integer NOT NULL,
    position_code varchar(50),
    record_state integer NOT NULL DEFAULT 2,
    second_name varchar(100),
    tax_id varchar(10),
    CONSTRAINT pk_ehd_person PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_ehd_person_organization_id ON ehd_person (organization_id);

-- [ЛІС] ehd_phone (EhdPhone)
CREATE TABLE IF NOT EXISTS ehd_phone (
    id uuid NOT NULL,
    caption text,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    entity_id varchar(64) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    number varchar(20),
    organization_id uuid NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    type_code varchar(20),
    CONSTRAINT pk_ehd_phone PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_ehd_phone_organization_id ON ehd_phone (organization_id);

-- [ЛІС] ehd_speciality (EhdSpeciality)
CREATE TABLE IF NOT EXISTS ehd_speciality (
    id uuid NOT NULL,
    attestation_date timestamp without time zone,
    attestation_name text,
    caption text,
    certificate_number text,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    entity_id uuid,
    level_code text,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    organization_id uuid NOT NULL,
    qualification_type_code text,
    record_state integer NOT NULL DEFAULT 2,
    speciality_code text,
    speciality_officio boolean NOT NULL,
    valid_to_date timestamp without time zone,
    CONSTRAINT pk_ehd_speciality PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_ehd_speciality_entity_id ON ehd_speciality (entity_id);
CREATE INDEX IF NOT EXISTS ix_ehd_speciality_organization_id ON ehd_speciality (organization_id);

-- [ЛІС] id_membership (IdMembership)
CREATE TABLE IF NOT EXISTS id_membership (
    id uuid NOT NULL,
    created_at timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    role_id uuid[] NOT NULL,
    tenant_id uuid NOT NULL,
    user_id uuid NOT NULL,
    CONSTRAINT pk_id_membership PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_id_membership_tenant_id_user_id ON id_membership (tenant_id, user_id);

-- [ЛІС] id_membership_division (IdMembershipDivision)
CREATE TABLE IF NOT EXISTS id_membership_division (
    membership_id uuid NOT NULL,
    division_id uuid NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_id_membership_division PRIMARY KEY (membership_id, division_id)
);
CREATE INDEX IF NOT EXISTS ix_id_membership_division_division_id ON id_membership_division (division_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_id_membership_division_tenant_id_membership_id_division_id ON id_membership_division (tenant_id, membership_id, division_id);

-- [ЛІС] id_membership_role (IdMembershipRole)
CREATE TABLE IF NOT EXISTS id_membership_role (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    membership_id uuid NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    role_id uuid NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_id_membership_role PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_id_membership_role_membership_id ON id_membership_role (membership_id);
CREATE INDEX IF NOT EXISTS ix_id_membership_role_role_id ON id_membership_role (role_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_id_membership_role_tenant_id_membership_id_role_id ON id_membership_role (tenant_id, membership_id, role_id);

-- [ЛІС] id_permission (IdPermission)
CREATE TABLE IF NOT EXISTS id_permission (
    code varchar(64) NOT NULL,
    caption varchar(512) NOT NULL,
    CONSTRAINT pk_id_permission PRIMARY KEY (code)
);

-- [ЛІС] id_role (IdRole)
CREATE TABLE IF NOT EXISTS id_role (
    id uuid NOT NULL,
    code varchar(64) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_system boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_id_role PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_id_role_tenant_id_code ON id_role (tenant_id, code);

-- [ЛІС] id_role_permission (IdRolePermission)
CREATE TABLE IF NOT EXISTS id_role_permission (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    permission_code varchar(64) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    role_id uuid NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_id_role_permission PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_id_role_permission_permission_code ON id_role_permission (permission_code);
CREATE INDEX IF NOT EXISTS ix_id_role_permission_role_id ON id_role_permission (role_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_id_role_permission_tenant_id_role_id_permission_code ON id_role_permission (tenant_id, role_id, permission_code);

-- [ЛІС] id_user (IdUser)
CREATE TABLE IF NOT EXISTS id_user (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    default_tenant_id uuid,
    display_name varchar(300),
    email varchar(256),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    sub varchar(256),
    CONSTRAINT pk_id_user PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_id_user_default_tenant_id ON id_user (default_tenant_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_id_user_sub ON id_user (sub);

-- [ЛІС] lab_access_rule (LabAccessRule)
CREATE TABLE IF NOT EXISTS lab_access_rule (
    id uuid NOT NULL,
    can_create boolean NOT NULL,
    can_delete boolean NOT NULL,
    can_read boolean NOT NULL,
    can_update boolean NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    resource_code varchar(128) NOT NULL,
    resource_type varchar(16) NOT NULL,
    subject_id uuid NOT NULL,
    subject_type varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_access_rule PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_access_rule_tenant_id_subject_type_subject_id ON lab_access_rule (tenant_id, subject_type, subject_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_access_rule_tenant_id_resource_type_resource_code_subject_type_subject_id ON lab_access_rule (tenant_id, resource_type, resource_code, subject_type, subject_id);

-- [ЛІС] lab_age_group (LabAgeGroup)
CREATE TABLE IF NOT EXISTS lab_age_group (
    id integer NOT NULL,
    age_from double precision NOT NULL,
    age_to double precision NOT NULL,
    age_unit varchar(8) NOT NULL,
    code varchar(64) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    sort_order integer NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_age_group PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_age_group_tenant_id_code ON lab_age_group (tenant_id, code);

-- [ЛІС] lab_analyzer (LabAnalyzer)
CREATE TABLE IF NOT EXISTS lab_analyzer (
    id uuid NOT NULL,
    analyzer_type_id integer NOT NULL,
    auto_query_orders boolean NOT NULL,
    avg_tat_minutes integer NOT NULL,
    baud_rate integer NOT NULL,
    code varchar(64) NOT NULL,
    com_port varchar(32),
    connection_mode varchar(8) NOT NULL,
    connector_id uuid,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    data_bits integer NOT NULL,
    department_id uuid,
    driver_config_json text,
    file_path varchar(512),
    file_poll_sec integer NOT NULL,
    flow_control varchar(16) NOT NULL,
    is_active boolean NOT NULL,
    is_online boolean NOT NULL,
    is_tcp_server boolean NOT NULL,
    kind varchar(16) NOT NULL DEFAULT 'ANALYZER',
    last_error varchar(1024),
    last_message_at timestamp without time zone,
    location varchar(256),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    offline_since timestamp without time zone,
    parity varchar(8) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    service_status varchar(16) NOT NULL DEFAULT 'ACTIVE',
    stop_bits varchar(16) NOT NULL,
    tcp_host varchar(128),
    tcp_port integer,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_analyzer PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_analyzer_analyzer_type_id ON lab_analyzer (analyzer_type_id);
CREATE INDEX IF NOT EXISTS ix_lab_analyzer_connector_id ON lab_analyzer (connector_id);
CREATE INDEX IF NOT EXISTS ix_lab_analyzer_department_id ON lab_analyzer (department_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_analyzer_tenant_id_code ON lab_analyzer (tenant_id, code);

-- [ЛІС] lab_analyzer_lockout (LabAnalyzerLockout)
CREATE TABLE IF NOT EXISTS lab_analyzer_lockout (
    id uuid NOT NULL,
    action varchar(512),
    analyzer_id uuid NOT NULL,
    cause varchar(512),
    comment varchar(1024),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    mode varchar(16) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    protocol_text text,
    qc_result_id uuid,
    reason varchar(512) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    resolved_at timestamp without time zone,
    resolved_by_id uuid,
    started_at timestamp without time zone NOT NULL,
    tenant_id uuid NOT NULL,
    test_code varchar(64),
    violations_json text NOT NULL,
    CONSTRAINT pk_lab_analyzer_lockout PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_analyzer_lockout_analyzer_id ON lab_analyzer_lockout (analyzer_id);
CREATE INDEX IF NOT EXISTS ix_lab_analyzer_lockout_tenant_id_analyzer_id_resolved_at ON lab_analyzer_lockout (tenant_id, analyzer_id, resolved_at);

-- [ЛІС] lab_analyzer_message (LabAnalyzerMessage)
CREATE TABLE IF NOT EXISTS lab_analyzer_message (
    id uuid NOT NULL,
    analyzer_id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    direction varchar(4) NOT NULL,
    error varchar(1024),
    message_key varchar(64),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    parsed_ok boolean NOT NULL,
    protocol varchar(16) NOT NULL,
    raw_text text NOT NULL,
    received_at timestamp without time zone NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    results_count integer NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_analyzer_message PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_analyzer_message_analyzer_id ON lab_analyzer_message (analyzer_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_analyzer_message_tenant_id_analyzer_id_message_key ON lab_analyzer_message (tenant_id, analyzer_id, message_key);

-- [ЛІС] lab_analyzer_parameter_map (LabAnalyzerParameterMap)
CREATE TABLE IF NOT EXISTS lab_analyzer_parameter_map (
    id uuid NOT NULL,
    analyzer_code varchar(64) NOT NULL,
    analyzer_id uuid NOT NULL,
    auto_dilution_factor double precision,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    factor double precision NOT NULL,
    is_enabled boolean NOT NULL,
    linearity_high double precision,
    linearity_low double precision,
    method_code varchar(64),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    offset double precision NOT NULL,
    priority integer,
    record_state integer NOT NULL DEFAULT 2,
    requires_dilution boolean NOT NULL,
    tenant_id uuid NOT NULL,
    test_code varchar(64) NOT NULL,
    unit_override varchar(64),
    CONSTRAINT pk_lab_analyzer_parameter_map PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_analyzer_parameter_map_analyzer_id ON lab_analyzer_parameter_map (analyzer_id);
CREATE INDEX IF NOT EXISTS ix_lab_analyzer_parameter_map_tenant_id ON lab_analyzer_parameter_map (tenant_id);

-- [ЛІС] lab_analyzer_service (LabAnalyzerService)
CREATE TABLE IF NOT EXISTS lab_analyzer_service (
    id uuid NOT NULL,
    analyzer_id uuid NOT NULL,
    avg_tat_minutes integer NOT NULL,
    biomaterial_type_id integer,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_enabled boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    note varchar(512),
    priority integer NOT NULL,
    profile_id uuid NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_analyzer_service PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_analyzer_service_analyzer_id ON lab_analyzer_service (analyzer_id);
CREATE INDEX IF NOT EXISTS ix_lab_analyzer_service_profile_id ON lab_analyzer_service (profile_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_analyzer_service_tenant_id_analyzer_id_profile_id ON lab_analyzer_service (tenant_id, analyzer_id, profile_id);

-- [ЛІС] lab_analyzer_type (LabAnalyzerType)
CREATE TABLE IF NOT EXISTS lab_analyzer_type (
    id integer NOT NULL,
    bop_base64 varchar(64),
    category varchar(32) NOT NULL,
    code varchar(64) NOT NULL,
    control_sum boolean NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    eop_base64 varchar(64),
    exch_type varchar(16) NOT NULL,
    full_text boolean NOT NULL,
    is_active boolean NOT NULL,
    manufacturer varchar(128),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    order_template varchar(64) NOT NULL,
    parser_kind varchar(64) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    sleep_ms integer NOT NULL,
    CONSTRAINT pk_lab_analyzer_type PRIMARY KEY (id)
);

-- [ЛІС] lab_antibiotic (LabAntibiotic)
CREATE TABLE IF NOT EXISTS lab_antibiotic (
    id integer NOT NULL,
    atc_code varchar(16),
    code varchar(64) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    default_disk_content_mcg double precision,
    eucast_code varchar(32),
    group_name varchar(128) NOT NULL,
    is_active boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    CONSTRAINT pk_lab_antibiotic PRIMARY KEY (id)
);

-- [ЛІС] lab_archive_cell (LabArchiveCell)
CREATE TABLE IF NOT EXISTS lab_archive_cell (
    id uuid NOT NULL,
    barcode varchar(32),
    col_num integer NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    disposal_reason varchar(256),
    disposed_at timestamp without time zone,
    expiry_at timestamp without time zone,
    is_disposed boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    rack_id uuid NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    row_num integer NOT NULL,
    sample_id uuid,
    stored_at timestamp without time zone,
    stored_by_id uuid,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_archive_cell PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_archive_cell_rack_id ON lab_archive_cell (rack_id);
CREATE INDEX IF NOT EXISTS ix_lab_archive_cell_sample_id ON lab_archive_cell (sample_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_archive_cell_tenant_id_rack_id_row_num_col_num ON lab_archive_cell (tenant_id, rack_id, row_num, col_num);

-- [ЛІС] lab_archive_rack (LabArchiveRack)
CREATE TABLE IF NOT EXISTS lab_archive_rack (
    id uuid NOT NULL,
    code varchar(64) NOT NULL,
    cols_count integer NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    freezer_name varchar(128),
    is_active boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    room_number varchar(64),
    rows_count integer NOT NULL,
    shelf_number varchar(32),
    temperature_celsius double precision NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_archive_rack PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_archive_rack_tenant_id ON lab_archive_rack (tenant_id);

-- [ЛІС] lab_assay_protocol (LabAssayProtocol)
CREATE TABLE IF NOT EXISTS lab_assay_protocol (
    id uuid NOT NULL,
    blank_subtract boolean NOT NULL,
    code varchar(32) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    cutoff_formula varchar(16),
    cutoff_k double precision,
    grey_high double precision,
    grey_low double precision,
    ic_ct_max double precision,
    ic_ct_min double precision,
    ic_target varchar(64),
    is_active boolean NOT NULL,
    kind varchar(8) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    nc_max_od double precision,
    pc_min_od double precision,
    record_state integer NOT NULL DEFAULT 2,
    targets_json text,
    tenant_id uuid NOT NULL,
    test_code varchar(64),
    CONSTRAINT pk_lab_assay_protocol PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_assay_protocol_tenant_id_code ON lab_assay_protocol (tenant_id, code);

-- [ЛІС] lab_audit_log (LabAuditLog)
CREATE TABLE IF NOT EXISTS lab_audit_log (
    id uuid NOT NULL,
    action varchar(64) NOT NULL,
    after_json text,
    at timestamp without time zone NOT NULL,
    before_json text,
    comment varchar(512),
    entity varchar(64) NOT NULL,
    entity_id varchar(64),
    ip varchar(64),
    tenant_id uuid NOT NULL,
    user_id varchar(64),
    user_name varchar(256),
    CONSTRAINT pk_lab_audit_log PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_audit_log_tenant_id_at ON lab_audit_log (tenant_id, at);
CREATE INDEX IF NOT EXISTS ix_lab_audit_log_tenant_id_entity_entity_id ON lab_audit_log (tenant_id, entity, entity_id);

-- [ЛІС] lab_audit_log_archive (LabAuditLogArchive)
CREATE TABLE IF NOT EXISTS lab_audit_log_archive (
    id uuid NOT NULL,
    action varchar(64) NOT NULL,
    after_json text,
    archived_at timestamp without time zone NOT NULL,
    at timestamp without time zone NOT NULL,
    before_json text,
    comment varchar(512),
    entity varchar(64) NOT NULL,
    entity_id varchar(64),
    ip varchar(64),
    tenant_id uuid NOT NULL,
    user_id varchar(64),
    user_name varchar(256),
    CONSTRAINT pk_lab_audit_log_archive PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_audit_log_archive_tenant_id_at ON lab_audit_log_archive (tenant_id, at);

-- [ЛІС] lab_biomaterial_type (LabBiomaterialType)
CREATE TABLE IF NOT EXISTS lab_biomaterial_type (
    id integer NOT NULL,
    code varchar(64) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    default_container varchar(128),
    is_active boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    stability_hours integer NOT NULL,
    temperature_regime varchar(32) NOT NULL,
    CONSTRAINT pk_lab_biomaterial_type PRIMARY KEY (id)
);

-- [ЛІС] lab_calibration (LabCalibration)
CREATE TABLE IF NOT EXISTS lab_calibration (
    id uuid NOT NULL,
    accepted boolean NOT NULL,
    analyzer_id uuid NOT NULL,
    calibration_value double precision,
    calibrator_lot varchar(64) NOT NULL,
    calibrator_name varchar(256),
    comment varchar(1024),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    next_due_at timestamp without time zone NOT NULL,
    performed_at timestamp without time zone NOT NULL,
    performed_by_id uuid,
    reagent_lot_id uuid,
    record_state integer NOT NULL DEFAULT 2,
    reject_reason varchar(512),
    tenant_id uuid NOT NULL,
    test_code varchar(64),
    unit varchar(64),
    valid_until timestamp without time zone NOT NULL,
    CONSTRAINT pk_lab_calibration PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_calibration_analyzer_id ON lab_calibration (analyzer_id);
CREATE INDEX IF NOT EXISTS ix_lab_calibration_reagent_lot_id ON lab_calibration (reagent_lot_id);
CREATE INDEX IF NOT EXISTS ix_lab_calibration_tenant_id_analyzer_id_test_code_performed_at ON lab_calibration (tenant_id, analyzer_id, test_code, performed_at);

-- [ЛІС] lab_call_attempt (LabCallAttempt)
CREATE TABLE IF NOT EXISTS lab_call_attempt (
    id uuid NOT NULL,
    callee_employee_id uuid,
    callee_name varchar(256) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    error varchar(512),
    method varchar(8) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_id uuid,
    pbx_call_id uuid,
    pbx_status varchar(32),
    phone varchar(32) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    result_id uuid,
    started_at timestamp without time zone NOT NULL,
    started_by_id uuid NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_call_attempt PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_call_attempt_tenant_id_started_at ON lab_call_attempt (tenant_id, started_at);

-- [ЛІС] lab_cancel_reason (LabCancelReason)
CREATE TABLE IF NOT EXISTS lab_cancel_reason (
    id integer NOT NULL,
    category varchar(32) NOT NULL,
    code varchar(64) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    sort_order integer NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_cancel_reason PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_cancel_reason_tenant_id_code ON lab_cancel_reason (tenant_id, code);

-- [ЛІС] lab_cash_register (LabCashRegister)
CREATE TABLE IF NOT EXISTS lab_cash_register (
    id uuid NOT NULL,
    adapter_code varchar(32) NOT NULL,
    code varchar(32) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    department_id uuid,
    fiscal_mode varchar(8) NOT NULL,
    fiscal_number varchar(32),
    is_active boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(128) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_cash_register PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_cash_register_department_id ON lab_cash_register (department_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_cash_register_tenant_id_code ON lab_cash_register (tenant_id, code);
CREATE INDEX IF NOT EXISTS ix_lab_cash_register_tenant_id_department_id ON lab_cash_register (tenant_id, department_id);

-- [ЛІС] lab_cash_shift (LabCashShift)
CREATE TABLE IF NOT EXISTS lab_cash_shift (
    id uuid NOT NULL,
    closed_at timestamp without time zone,
    closed_by_id uuid,
    closing_cash_actual numeric(18,2),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    fiscal_shift_ref varchar(64),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    note varchar(512),
    number varchar(32) NOT NULL,
    opened_at timestamp without time zone NOT NULL,
    opened_by_id uuid,
    opening_cash numeric(18,2) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    register_id uuid NOT NULL,
    status varchar(8) NOT NULL,
    tenant_id uuid NOT NULL,
    z_report_json text,
    z_report_number integer,
    CONSTRAINT pk_lab_cash_shift PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_cash_shift_register_id ON lab_cash_shift (register_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_cash_shift_tenant_id_number ON lab_cash_shift (tenant_id, number);
CREATE INDEX IF NOT EXISTS ix_lab_cash_shift_tenant_id_register_id ON lab_cash_shift (tenant_id, register_id);
CREATE INDEX IF NOT EXISTS ix_lab_cash_shift_tenant_id_register_id_status ON lab_cash_shift (tenant_id, register_id, status);

-- [ЛІС] lab_cito_sla_rule (LabCitoSlaRule)
CREATE TABLE IF NOT EXISTS lab_cito_sla_rule (
    id uuid NOT NULL,
    category varchar(64),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    department_id uuid,
    is_active boolean NOT NULL,
    kind varchar(16) NOT NULL,
    minutes integer NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    note varchar(256),
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_cito_sla_rule PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_cito_sla_rule_tenant_id_kind_department_id_category ON lab_cito_sla_rule (tenant_id, kind, department_id, category);

-- [ЛІС] lab_collection_point_profile (LabCollectionPointProfile)
CREATE TABLE IF NOT EXISTS lab_collection_point_profile (
    id uuid NOT NULL,
    address varchar(512),
    courier_route_id uuid,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    default_tube_set_json text,
    division_id uuid NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    notes varchar(1024),
    record_state integer NOT NULL DEFAULT 2,
    responsible_nurse_id uuid,
    tenant_id uuid NOT NULL,
    work_schedule varchar(512),
    CONSTRAINT pk_lab_collection_point_profile PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_collection_point_profile_courier_route_id ON lab_collection_point_profile (courier_route_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_collection_point_profile_division_id ON lab_collection_point_profile (division_id);
CREATE INDEX IF NOT EXISTS ix_lab_collection_point_profile_tenant_id ON lab_collection_point_profile (tenant_id);

-- [ЛІС] lab_comparability_study (LabComparabilityStudy)
CREATE TABLE IF NOT EXISTS lab_comparability_study (
    id uuid NOT NULL,
    analyzer_ids_json text NOT NULL,
    concentration_range varchar(128),
    conclusion_comment varchar(2000),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    criterion_pct double precision,
    kind varchar(32) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    nonconformity_id uuid,
    performed_at timestamp without time zone,
    period_months integer NOT NULL,
    planned_at timestamp without time zone NOT NULL,
    planned_samples integer NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    reference_analyzer_id uuid NOT NULL,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    test_code varchar(64) NOT NULL,
    CONSTRAINT pk_lab_comparability_study PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_comparability_study_tenant_id_test_code_planned_at ON lab_comparability_study (tenant_id, test_code, planned_at);

-- [ЛІС] lab_comparability_value (LabComparabilityValue)
CREATE TABLE IF NOT EXISTS lab_comparability_value (
    id uuid NOT NULL,
    analyzer_id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    result_id uuid,
    sample_label varchar(64) NOT NULL,
    study_id uuid NOT NULL,
    tenant_id uuid NOT NULL,
    value double precision NOT NULL,
    value_source varchar(16) NOT NULL,
    CONSTRAINT pk_lab_comparability_value PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_comparability_value_tenant_id_study_id_sample_label_analyzer_id ON lab_comparability_value (tenant_id, study_id, sample_label, analyzer_id);

-- [ЛІС] lab_conclusion_template (LabConclusionTemplate)
CREATE TABLE IF NOT EXISTS lab_conclusion_template (
    id uuid NOT NULL,
    code varchar(32) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    profile_id uuid,
    record_state integer NOT NULL DEFAULT 2,
    service_catalog_service_id uuid,
    tenant_id uuid NOT NULL,
    text varchar(4000) NOT NULL,
    CONSTRAINT pk_lab_conclusion_template PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_conclusion_template_tenant_id_code ON lab_conclusion_template (tenant_id, code);

-- [ЛІС] lab_connector_command (LabConnectorCommand)
CREATE TABLE IF NOT EXISTS lab_connector_command (
    id uuid NOT NULL,
    connector_id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    delivered_at timestamp without time zone,
    is_delivered boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    payload text,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    type varchar(32) NOT NULL,
    CONSTRAINT pk_lab_connector_command PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_connector_command_tenant_id ON lab_connector_command (tenant_id);

-- [ЛІС] lab_connector_installation (LabConnectorInstallation)
CREATE TABLE IF NOT EXISTS lab_connector_installation (
    id uuid NOT NULL,
    api_key_hash varchar(128),
    buffered_count integer NOT NULL,
    config_version integer NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    heartbeat_interval_sec integer NOT NULL,
    host_name varchar(128),
    install_key varchar(64) NOT NULL,
    install_key_used boolean NOT NULL,
    last_heartbeat_at timestamp without time zone,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    os_description varchar(256),
    poll_interval_sec integer NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    registered_at timestamp without time zone,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    update_status varchar(512),
    update_status_at timestamp without time zone,
    uptime_sec bigint NOT NULL,
    version varchar(64),
    CONSTRAINT pk_lab_connector_installation PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_connector_installation_api_key_hash ON lab_connector_installation (api_key_hash);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_connector_installation_install_key ON lab_connector_installation (install_key);
CREATE INDEX IF NOT EXISTS ix_lab_connector_installation_tenant_id ON lab_connector_installation (tenant_id);

-- [ЛІС] lab_connector_log (LabConnectorLog)
CREATE TABLE IF NOT EXISTS lab_connector_log (
    id uuid NOT NULL,
    analyzer_id uuid,
    at timestamp without time zone NOT NULL,
    connector_id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    level varchar(16) NOT NULL,
    message text NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_connector_log PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_connector_log_tenant_id ON lab_connector_log (tenant_id);

-- [ЛІС] lab_cost_norm (LabCostNorm)
CREATE TABLE IF NOT EXISTS lab_cost_norm (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    item_id uuid NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    note varchar(512),
    qty_per_test numeric(18,2) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    test_code varchar(64) NOT NULL,
    CONSTRAINT pk_lab_cost_norm PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_cost_norm_tenant_id_test_code_item_id ON lab_cost_norm (tenant_id, test_code, item_id);

-- [ЛІС] lab_counting_template (LabCountingTemplate)
CREATE TABLE IF NOT EXISTS lab_counting_template (
    id uuid NOT NULL,
    allowed_targets varchar(64) NOT NULL,
    applies_to varchar(512),
    cells_json text NOT NULL,
    code varchar(64) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    default_target integer NOT NULL,
    is_active boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    morphology_json text,
    name varchar(256) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    sort_order integer NOT NULL,
    tenant_id uuid NOT NULL,
    wbc_test_code varchar(64),
    CONSTRAINT pk_lab_counting_template PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_counting_template_tenant_id_code ON lab_counting_template (tenant_id, code);

-- [ЛІС] lab_courier_checkpoint (LabCourierCheckpoint)
CREATE TABLE IF NOT EXISTS lab_courier_checkpoint (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    department_id uuid NOT NULL,
    kind varchar(16) NOT NULL,
    latitude double precision,
    longitude double precision,
    manifest_id uuid NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    note varchar(512),
    record_state integer NOT NULL DEFAULT 2,
    scanned_at timestamp without time zone NOT NULL,
    scanned_by_id uuid,
    temperature double precision,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_courier_checkpoint PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_courier_checkpoint_department_id ON lab_courier_checkpoint (department_id);
CREATE INDEX IF NOT EXISTS ix_lab_courier_checkpoint_manifest_id ON lab_courier_checkpoint (manifest_id);
CREATE INDEX IF NOT EXISTS ix_lab_courier_checkpoint_tenant_id_manifest_id_scanned_at ON lab_courier_checkpoint (tenant_id, manifest_id, scanned_at);

-- [ЛІС] lab_courier_route (LabCourierRoute)
CREATE TABLE IF NOT EXISTS lab_courier_route (
    id uuid NOT NULL,
    code varchar(64) NOT NULL,
    courier_employee_id uuid,
    courier_name varchar(128),
    courier_phone varchar(32),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    max_transit_minutes integer,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_courier_route PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_courier_route_tenant_id_code ON lab_courier_route (tenant_id, code);

-- [ЛІС] lab_courier_route_point (LabCourierRoutePoint)
CREATE TABLE IF NOT EXISTS lab_courier_route_point (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    department_id uuid NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    planned_offset_minutes integer,
    record_state integer NOT NULL DEFAULT 2,
    route_id uuid NOT NULL,
    seq integer NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_courier_route_point PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_courier_route_point_department_id ON lab_courier_route_point (department_id);
CREATE INDEX IF NOT EXISTS ix_lab_courier_route_point_route_id ON lab_courier_route_point (route_id);
CREATE INDEX IF NOT EXISTS ix_lab_courier_route_point_tenant_id_route_id_seq ON lab_courier_route_point (tenant_id, route_id, seq);

-- [ЛІС] lab_courier_scan (LabCourierScan)
CREATE TABLE IF NOT EXISTS lab_courier_scan (
    id uuid NOT NULL,
    accuracy_m double precision,
    action varchar(16) NOT NULL,
    checkpoint_id uuid,
    client_event_id uuid NOT NULL,
    code varchar(64) NOT NULL,
    courier_id uuid,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    department_id uuid,
    device_id varchar(128),
    latitude double precision,
    longitude double precision,
    manifest_id uuid,
    message varchar(512),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    result varchar(16) NOT NULL,
    scanned_at timestamp without time zone NOT NULL,
    synced_at timestamp without time zone NOT NULL,
    temperature double precision,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_courier_scan PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_courier_scan_tenant_id_client_event_id ON lab_courier_scan (tenant_id, client_event_id);
CREATE INDEX IF NOT EXISTS ix_lab_courier_scan_tenant_id_scanned_at ON lab_courier_scan (tenant_id, scanned_at);

-- [ЛІС] lab_critical_alert (LabCriticalAlert)
CREATE TABLE IF NOT EXISTS lab_critical_alert (
    id uuid NOT NULL,
    ack_by_id uuid,
    ack_by_name varchar(256),
    ack_source varchar(16),
    acknowledged_at timestamp without time zone,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    detected_at timestamp without time zone NOT NULL,
    doctor_channels varchar(64),
    doctor_employee_id uuid,
    doctor_name varchar(256),
    doctor_notified_at timestamp without time zone,
    escalate_at timestamp without time zone NOT NULL,
    escalated_at timestamp without time zone,
    escalated_to_ids varchar(512),
    escalation_level integer NOT NULL,
    flag varchar(16) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    note varchar(1024),
    notified_late boolean NOT NULL,
    order_id uuid NOT NULL,
    order_test_id uuid NOT NULL,
    panic_call_id uuid,
    patient_id uuid NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    result_at timestamp without time zone,
    result_id uuid NOT NULL,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    test_code varchar(64) NOT NULL,
    CONSTRAINT pk_lab_critical_alert PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_critical_alert_doctor_employee_id ON lab_critical_alert (doctor_employee_id);
CREATE INDEX IF NOT EXISTS ix_lab_critical_alert_patient_id ON lab_critical_alert (patient_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_critical_alert_tenant_id_result_id ON lab_critical_alert (tenant_id, result_id);
CREATE INDEX IF NOT EXISTS ix_lab_critical_alert_tenant_id_status_escalate_at ON lab_critical_alert (tenant_id, status, escalate_at);

-- [ЛІС] lab_critical_escalation_step (LabCriticalEscalationStep)
CREATE TABLE IF NOT EXISTS lab_critical_escalation_step (
    id uuid NOT NULL,
    after_minutes integer NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    employee_id uuid,
    is_active boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    step_no integer NOT NULL,
    tenant_id uuid NOT NULL,
    title varchar(128) NOT NULL,
    CONSTRAINT pk_lab_critical_escalation_step PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_critical_escalation_step_tenant_id_step_no ON lab_critical_escalation_step (tenant_id, step_no);

-- [ЛІС] lab_critical_value (LabCriticalValue)
CREATE TABLE IF NOT EXISTS lab_critical_value (
    id uuid NOT NULL,
    approved_at timestamp without time zone,
    approved_by_id uuid,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    crit_high double precision,
    crit_low double precision,
    is_active boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    note varchar(1000),
    record_state integer NOT NULL DEFAULT 2,
    review_due_at timestamp without time zone,
    source varchar(256),
    tenant_id uuid NOT NULL,
    test_code varchar(64) NOT NULL,
    unit varchar(64),
    CONSTRAINT pk_lab_critical_value PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_critical_value_tenant_id_test_code_is_active ON lab_critical_value (tenant_id, test_code, is_active);

-- [ЛІС] lab_culture_order (LabCultureOrder)
CREATE TABLE IF NOT EXISTS lab_culture_order (
    id uuid NOT NULL,
    admission_at timestamp without time zone,
    cfu_per_ml varchar(64),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    culture_medium varchar(128) NOT NULL,
    final_microscopy_description text,
    growth_detected boolean,
    growth_intensity varchar(16),
    hospital_acquired boolean,
    hospital_acquired_auto boolean NOT NULL,
    hospital_acquired_set_by_id uuid,
    incubation_hours_recommended integer NOT NULL,
    incubation_start timestamp without time zone NOT NULL,
    infection_locus_code varchar(32),
    infection_type varchar(128),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_id uuid NOT NULL,
    order_test_id uuid NOT NULL,
    preliminary_report text,
    record_state integer NOT NULL DEFAULT 2,
    specimen_locus varchar(128),
    specimen_taken_at timestamp without time zone,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_culture_order PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_culture_order_order_id ON lab_culture_order (order_id);
CREATE INDEX IF NOT EXISTS ix_lab_culture_order_order_test_id ON lab_culture_order (order_test_id);
CREATE INDEX IF NOT EXISTS ix_lab_culture_order_tenant_id ON lab_culture_order (tenant_id);

-- [ЛІС] lab_db_backup (LabDbBackup)
CREATE TABLE IF NOT EXISTS lab_db_backup (
    id uuid NOT NULL,
    app_version varchar(32),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    error varchar(1000),
    file_name varchar(256) NOT NULL,
    kind varchar(16) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    note varchar(500),
    record_state integer NOT NULL DEFAULT 2,
    row_count bigint NOT NULL,
    sha256 varchar(64),
    size_bytes bigint NOT NULL,
    status varchar(16) NOT NULL,
    table_count integer NOT NULL,
    tenant_id uuid NOT NULL,
    verified_at timestamp without time zone,
    verify_message varchar(1000),
    verify_rows bigint,
    verify_status varchar(16),
    verify_tables integer,
    CONSTRAINT pk_lab_db_backup PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_db_backup_tenant_id_created_on ON lab_db_backup (tenant_id, created_on);

-- [ЛІС] lab_differential_count (LabDifferentialCount)
CREATE TABLE IF NOT EXISTS lab_differential_count (
    id uuid NOT NULL,
    counted_at timestamp without time zone NOT NULL,
    counted_by_id uuid,
    counts_json text NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_current boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    morphology_comment varchar(2000),
    order_id uuid NOT NULL,
    order_test_id uuid,
    record_state integer NOT NULL DEFAULT 2,
    target integer NOT NULL,
    template_code varchar(64) NOT NULL,
    tenant_id uuid NOT NULL,
    total integer NOT NULL,
    wbc double precision,
    CONSTRAINT pk_lab_differential_count PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_differential_count_tenant_id_order_id_template_code ON lab_differential_count (tenant_id, order_id, template_code);

-- [ЛІС] lab_discount (LabDiscount)
CREATE TABLE IF NOT EXISTS lab_discount (
    id uuid NOT NULL,
    code varchar(32) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    kind varchar(16) NOT NULL,
    max_uses integer,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    note varchar(512),
    percent numeric(18,2) NOT NULL,
    promo_code varchar(32),
    record_state integer NOT NULL DEFAULT 2,
    requires_document boolean NOT NULL,
    tenant_id uuid NOT NULL,
    used_count integer NOT NULL,
    valid_from timestamp without time zone,
    valid_to timestamp without time zone,
    CONSTRAINT pk_lab_discount PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_discount_tenant_id_code ON lab_discount (tenant_id, code);
CREATE INDEX IF NOT EXISTS ix_lab_discount_tenant_id_promo_code ON lab_discount (tenant_id, promo_code);

-- [ЛІС] lab_dispatch_panel (LabDispatchPanel)
CREATE TABLE IF NOT EXISTS lab_dispatch_panel (
    id uuid NOT NULL,
    code varchar(32) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    crit_minutes integer NOT NULL,
    display_order integer NOT NULL,
    is_enabled boolean NOT NULL,
    max_rows integer NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    title varchar(128),
    warn_minutes integer NOT NULL,
    CONSTRAINT pk_lab_dispatch_panel PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_dispatch_panel_tenant_id_code ON lab_dispatch_panel (tenant_id, code);

-- [ЛІС] lab_dispatch_settings (LabDispatchSettings)
CREATE TABLE IF NOT EXISTS lab_dispatch_settings (
    id uuid NOT NULL,
    cito_sla_hours integer NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    default_sla_hours integer NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    refresh_seconds integer NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_dispatch_settings PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_dispatch_settings_tenant_id ON lab_dispatch_settings (tenant_id);

-- [ЛІС] lab_document (LabDocument)
CREATE TABLE IF NOT EXISTS lab_document (
    id uuid NOT NULL,
    category varchar(16) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    current_version integer NOT NULL,
    description varchar(1024),
    kind varchar(8) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    owner_id uuid,
    record_state integer NOT NULL DEFAULT 2,
    roles varchar(512),
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_document PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_document_tenant_id_category ON lab_document (tenant_id, category);

-- [ЛІС] lab_document_version (LabDocumentVersion)
CREATE TABLE IF NOT EXISTS lab_document_version (
    id uuid NOT NULL,
    comment varchar(512),
    content bytea NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    document_id uuid NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    saved_by_id uuid,
    sha256 varchar(64) NOT NULL,
    size_bytes bigint NOT NULL,
    tenant_id uuid NOT NULL,
    version_no integer NOT NULL,
    CONSTRAINT pk_lab_document_version PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_document_version_tenant_id_document_id_version_no ON lab_document_version (tenant_id, document_id, version_no);

-- [ЛІС] lab_downtime_incident (LabDowntimeIncident)
CREATE TABLE IF NOT EXISTS lab_downtime_incident (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    ended_at timestamp without time zone,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    nonconformity_id uuid,
    reason varchar(1024),
    reconcile_note varchar(2000),
    reconciled_at timestamp without time zone,
    reconciled_by_id uuid,
    record_state integer NOT NULL DEFAULT 2,
    started_at timestamp without time zone NOT NULL,
    status varchar(16) NOT NULL,
    summary_json text,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_downtime_incident PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_downtime_incident_tenant_id_started_at ON lab_downtime_incident (tenant_id, started_at);

-- [ЛІС] lab_duty_shift (LabDutyShift)
CREATE TABLE IF NOT EXISTS lab_duty_shift (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    department_id uuid NOT NULL,
    employee_id uuid NOT NULL,
    ends_at timestamp without time zone NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    note varchar(256),
    record_state integer NOT NULL DEFAULT 2,
    shift varchar(8) NOT NULL,
    starts_at timestamp without time zone NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_duty_shift PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_duty_shift_employee_id ON lab_duty_shift (employee_id);
CREATE INDEX IF NOT EXISTS ix_lab_duty_shift_tenant_id_department_id_starts_at ON lab_duty_shift (tenant_id, department_id, starts_at);

-- [ЛІС] lab_ehealth_exchange_log (LabEhealthExchangeLog)
CREATE TABLE IF NOT EXISTS lab_ehealth_exchange_log (
    id uuid NOT NULL,
    at timestamp without time zone NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    duration_ms integer NOT NULL,
    method varchar(8) NOT NULL,
    mode varchar(8) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    request_json text,
    response_json text,
    status_code integer,
    tenant_id uuid NOT NULL,
    url varchar(512) NOT NULL,
    CONSTRAINT pk_lab_ehealth_exchange_log PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_ehealth_exchange_log_tenant_id_at ON lab_ehealth_exchange_log (tenant_id, at);

-- [ЛІС] lab_ehealth_intervention (LabEhealthIntervention)
CREATE TABLE IF NOT EXISTS lab_ehealth_intervention (
    id uuid NOT NULL,
    category varchar(64) NOT NULL,
    code varchar(64) NOT NULL,
    code_system varchar(128) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(512) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    service_group varchar(32),
    source_version varchar(32),
    synced_on timestamp without time zone,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_ehealth_intervention PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_ehealth_intervention_tenant_id_code ON lab_ehealth_intervention (tenant_id, code);

-- [ЛІС] lab_ehealth_party_map (LabEhealthPartyMap)
CREATE TABLE IF NOT EXISTS lab_ehealth_party_map (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    display_name varchar(256),
    ehealth_id uuid NOT NULL,
    kind varchar(16) NOT NULL,
    local_id uuid NOT NULL,
    matched_by varchar(8) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_ehealth_party_map PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_ehealth_party_map_tenant_id_kind_ehealth_id ON lab_ehealth_party_map (tenant_id, kind, ehealth_id);

-- [ЛІС] lab_ehealth_sign_session (LabEhealthSignSession)
CREATE TABLE IF NOT EXISTS lab_ehealth_sign_session (
    id uuid NOT NULL,
    completed_at timestamp without time zone,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    employee_id uuid NOT NULL,
    error varchar(1024),
    expires_at timestamp without time zone,
    key_source varchar(16) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_ids_json text NOT NULL,
    provider_session_id varchar(128),
    record_state integer NOT NULL DEFAULT 2,
    result_json text,
    signer varchar(16) NOT NULL,
    state varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    user_action_json text,
    CONSTRAINT pk_lab_ehealth_sign_session PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_ehealth_sign_session_tenant_id_employee_id_state ON lab_ehealth_sign_session (tenant_id, employee_id, state);

-- [ЛІС] lab_ehealth_specimen (LabEhealthSpecimen)
CREATE TABLE IF NOT EXISTS lab_ehealth_specimen (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    ehealth_id uuid NOT NULL,
    job_id uuid,
    last_error varchar(1024),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_id uuid NOT NULL,
    package_hash varchar(128),
    package_json text,
    patient_id uuid NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    registered_at timestamp without time zone,
    sample_id uuid NOT NULL,
    signed_by varchar(64),
    signed_data text,
    signed_on timestamp without time zone,
    status varchar(32) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_ehealth_specimen PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_ehealth_specimen_sample_id ON lab_ehealth_specimen (sample_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_ehealth_specimen_tenant_id_ehealth_id ON lab_ehealth_specimen (tenant_id, ehealth_id);
CREATE INDEX IF NOT EXISTS ix_lab_ehealth_specimen_tenant_id_sample_id ON lab_ehealth_specimen (tenant_id, sample_id);

-- [ЛІС] lab_ehealth_submission (LabEhealthSubmission)
CREATE TABLE IF NOT EXISTS lab_ehealth_submission (
    id uuid NOT NULL,
    attempts integer NOT NULL,
    cert_serial varchar(64),
    completed_at timestamp without time zone,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    diagnostic_report_id uuid,
    ehealth_report_id uuid,
    job_id uuid,
    kind varchar(16) NOT NULL,
    last_error varchar(1024),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    next_attempt_at timestamp without time zone,
    order_id uuid NOT NULL,
    package_hash varchar(128),
    package_json text,
    record_state integer NOT NULL DEFAULT 2,
    signed_by varchar(64),
    signed_by_name varchar(256),
    signed_data text,
    signed_on timestamp without time zone,
    status varchar(32) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_ehealth_submission PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_ehealth_submission_order_id ON lab_ehealth_submission (order_id);
CREATE INDEX IF NOT EXISTS ix_lab_ehealth_submission_tenant_id_order_id_status ON lab_ehealth_submission (tenant_id, order_id, status);

-- [ЛІС] lab_employee_messenger_link (LabEmployeeMessengerLink)
CREATE TABLE IF NOT EXISTS lab_employee_messenger_link (
    id uuid NOT NULL,
    channel varchar(16) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    employee_id uuid NOT NULL,
    external_id varchar(128) NOT NULL,
    linked_at timestamp without time zone NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    revoked_at timestamp without time zone,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_employee_messenger_link PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_employee_messenger_link_tenant_id_channel_external_id ON lab_employee_messenger_link (tenant_id, channel, external_id);
CREATE INDEX IF NOT EXISTS ix_lab_employee_messenger_link_tenant_id_employee_id_channel ON lab_employee_messenger_link (tenant_id, employee_id, channel);

-- [ЛІС] lab_employee_settings (LabEmployeeSettings)
CREATE TABLE IF NOT EXISTS lab_employee_settings (
    employee_id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    digital_signature_cert_id varchar(128),
    is_active boolean NOT NULL,
    is_doctor boolean NOT NULL,
    lab_role varchar(32)[] NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    position_name varchar(256),
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_employee_settings PRIMARY KEY (employee_id)
);
CREATE INDEX IF NOT EXISTS ix_lab_employee_settings_tenant_id ON lab_employee_settings (tenant_id);

-- [ЛІС] lab_epi_signal (LabEpiSignal)
CREATE TABLE IF NOT EXISTS lab_epi_signal (
    id uuid NOT NULL,
    closed_at timestamp without time zone,
    closed_by_id uuid,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    detected_at timestamp without time zone NOT NULL,
    isolate_count integer NOT NULL,
    isolate_ids text NOT NULL,
    min_isolates integer NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    note varchar(1024),
    notified_count integer NOT NULL,
    organism_code varchar(64) NOT NULL,
    organism_name varchar(256),
    phenotype varchar(16) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    reviewed_at timestamp without time zone,
    reviewed_by_id uuid,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    ward varchar(256) NOT NULL,
    window_days integer NOT NULL,
    window_end timestamp without time zone NOT NULL,
    window_start timestamp without time zone NOT NULL,
    CONSTRAINT pk_lab_epi_signal PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_epi_signal_tenant_id_status_detected_at ON lab_epi_signal (tenant_id, status, detected_at);
CREATE INDEX IF NOT EXISTS ix_lab_epi_signal_tenant_id_phenotype_organism_code_ward ON lab_epi_signal (tenant_id, phenotype, organism_code, ward);

-- [ЛІС] lab_epi_signal_rule (LabEpiSignalRule)
CREATE TABLE IF NOT EXISTS lab_epi_signal_rule (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    min_isolates integer NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    phenotype varchar(16) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    window_days integer NOT NULL,
    CONSTRAINT pk_lab_epi_signal_rule PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_epi_signal_rule_tenant_id_phenotype ON lab_epi_signal_rule (tenant_id, phenotype);

-- [ЛІС] lab_eqa_alternative (LabEqaAlternative)
CREATE TABLE IF NOT EXISTS lab_eqa_alternative (
    id uuid NOT NULL,
    analyzer_id uuid,
    assessment_type varchar(32) NOT NULL,
    comment varchar(2000),
    conclusion varchar(16),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    criterion varchar(512),
    criterion_pct double precision,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    nonconformity_id uuid,
    partner varchar(256),
    performed_at timestamp without time zone NOT NULL,
    plan_frequency varchar(128),
    record_state integer NOT NULL DEFAULT 2,
    samples_json text NOT NULL,
    tenant_id uuid NOT NULL,
    test_code varchar(64) NOT NULL,
    CONSTRAINT pk_lab_eqa_alternative PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_eqa_alternative_tenant_id_test_code_performed_at ON lab_eqa_alternative (tenant_id, test_code, performed_at);

-- [ЛІС] lab_eqa_analyte (LabEqaAnalyte)
CREATE TABLE IF NOT EXISTS lab_eqa_analyte (
    id uuid NOT NULL,
    analyzer_id uuid,
    conversion_factor double precision NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    method varchar(256),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    program_id uuid NOT NULL,
    provider_analyte_code varchar(128),
    provider_unit varchar(64),
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    test_code varchar(64) NOT NULL,
    CONSTRAINT pk_lab_eqa_analyte PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_eqa_analyte_program_id ON lab_eqa_analyte (program_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_eqa_analyte_tenant_id_program_id_test_code_analyzer_id ON lab_eqa_analyte (tenant_id, program_id, test_code, analyzer_id);

-- [ЛІС] lab_eqa_program (LabEqaProgram)
CREATE TABLE IF NOT EXISTS lab_eqa_program (
    id uuid NOT NULL,
    capa_on_repeated_questionable boolean NOT NULL,
    certificate_content bytea,
    certificate_content_type varchar(128),
    certificate_file_name varchar(256),
    contact_person varchar(256),
    contract_number varchar(128),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    participant_id uuid,
    period_from timestamp without time zone,
    period_to timestamp without time zone,
    provider varchar(256) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    rounds_per_year integer NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_eqa_program PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_eqa_program_tenant_id ON lab_eqa_program (tenant_id);

-- [ЛІС] lab_eqa_result (LabEqaResult)
CREATE TABLE IF NOT EXISTS lab_eqa_result (
    id uuid NOT NULL,
    analyte_id uuid NOT NULL,
    analyzer_id uuid,
    assigned_value double precision,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    deviation_pct double precision,
    evaluated_at timestamp without time zone,
    evaluation varchar(16) NOT NULL,
    evaluation_basis varchar(16),
    lower_limit double precision,
    measured_at timestamp without time zone,
    measured_value double precision,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    nonconformity_id uuid,
    participants integer,
    peer_mean double precision,
    peer_sd double precision,
    provider_evaluation varchar(16),
    record_state integer NOT NULL DEFAULT 2,
    round_id uuid NOT NULL,
    sample_id uuid NOT NULL,
    sdi double precision,
    sigma_pt double precision,
    tea_pct double precision,
    tenant_id uuid NOT NULL,
    test_code varchar(64) NOT NULL,
    upper_limit double precision,
    value_source varchar(16),
    within_tea boolean,
    z_score double precision,
    CONSTRAINT pk_lab_eqa_result PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_eqa_result_analyte_id ON lab_eqa_result (analyte_id);
CREATE INDEX IF NOT EXISTS ix_lab_eqa_result_sample_id ON lab_eqa_result (sample_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_eqa_result_tenant_id_sample_id_analyte_id ON lab_eqa_result (tenant_id, sample_id, analyte_id);
CREATE INDEX IF NOT EXISTS ix_lab_eqa_result_tenant_id_test_code_analyzer_id ON lab_eqa_result (tenant_id, test_code, analyzer_id);

-- [ЛІС] lab_eqa_round (LabEqaRound)
CREATE TABLE IF NOT EXISTS lab_eqa_round (
    id uuid NOT NULL,
    closed_at timestamp without time zone,
    closed_by_id uuid,
    comment varchar(1024),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    due_at timestamp without time zone NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    no_action_justification varchar(2000),
    program_id uuid NOT NULL,
    received_at timestamp without time zone NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    round_number varchar(64) NOT NULL,
    status varchar(16) NOT NULL,
    submitted_at timestamp without time zone,
    submitted_by_id uuid,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_eqa_round PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_eqa_round_program_id ON lab_eqa_round (program_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_eqa_round_tenant_id_program_id_round_number ON lab_eqa_round (tenant_id, program_id, round_number);
CREATE INDEX IF NOT EXISTS ix_lab_eqa_round_tenant_id_status_due_at ON lab_eqa_round (tenant_id, status, due_at);

-- [ЛІС] lab_eqa_sample (LabEqaSample)
CREATE TABLE IF NOT EXISTS lab_eqa_sample (
    id uuid NOT NULL,
    barcode varchar(32) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    round_id uuid NOT NULL,
    sample_code varchar(64) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_eqa_sample PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_eqa_sample_round_id ON lab_eqa_sample (round_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_eqa_sample_tenant_id_barcode ON lab_eqa_sample (tenant_id, barcode);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_eqa_sample_tenant_id_round_id_sample_code ON lab_eqa_sample (tenant_id, round_id, sample_code);

-- [ЛІС] lab_equipment_document (LabEquipmentDocument)
CREATE TABLE IF NOT EXISTS lab_equipment_document (
    id uuid NOT NULL,
    analyzer_id uuid NOT NULL,
    content bytea NOT NULL,
    content_type varchar(128) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    file_name varchar(256) NOT NULL,
    kind varchar(32) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    note varchar(512),
    record_state integer NOT NULL DEFAULT 2,
    size_bytes bigint NOT NULL,
    tenant_id uuid NOT NULL,
    uploaded_at timestamp without time zone NOT NULL,
    uploaded_by_id uuid,
    CONSTRAINT pk_lab_equipment_document PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_equipment_document_tenant_id_analyzer_id ON lab_equipment_document (tenant_id, analyzer_id);

-- [ЛІС] lab_equipment_downtime (LabEquipmentDowntime)
CREATE TABLE IF NOT EXISTS lab_equipment_downtime (
    id uuid NOT NULL,
    analyzer_id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    ended_at timestamp without time zone,
    ended_by_id uuid,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    qc_check_json text,
    reason varchar(1024) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    return_justification varchar(2048),
    return_mode varchar(16),
    started_at timestamp without time zone NOT NULL,
    started_by_id uuid,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_equipment_downtime PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_equipment_downtime_tenant_id_analyzer_id_ended_at ON lab_equipment_downtime (tenant_id, analyzer_id, ended_at);

-- [ЛІС] lab_equipment_event (LabEquipmentEvent)
CREATE TABLE IF NOT EXISTS lab_equipment_event (
    id uuid NOT NULL,
    affects_results boolean NOT NULL,
    analyzer_id uuid NOT NULL,
    calibration_id uuid,
    checklist_json text,
    correction_reason varchar(1024),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    description varchar(4000) NOT NULL,
    device_code varchar(64),
    downtime_id uuid,
    ended_at timestamp without time zone,
    kind varchar(32) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    nonconformity_id uuid,
    performer_external varchar(256),
    performer_id uuid,
    plan_id uuid,
    record_state integer NOT NULL DEFAULT 2,
    recorded_by_id uuid,
    replaced_parts varchar(2048),
    revision integer NOT NULL,
    severity varchar(16),
    signed_at timestamp without time zone,
    signed_by_id uuid,
    source varchar(16) NOT NULL,
    started_at timestamp without time zone NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_equipment_event PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_equipment_event_tenant_id_analyzer_id_started_at ON lab_equipment_event (tenant_id, analyzer_id, started_at);
CREATE INDEX IF NOT EXISTS ix_lab_equipment_event_tenant_id_plan_id_analyzer_id ON lab_equipment_event (tenant_id, plan_id, analyzer_id);

-- [ЛІС] lab_equipment_lookback (LabEquipmentLookback)
CREATE TABLE IF NOT EXISTS lab_equipment_lookback (
    id uuid NOT NULL,
    analyzer_id uuid NOT NULL,
    barcode varchar(64),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    event_id uuid NOT NULL,
    measured_at timestamp without time zone NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    note varchar(1024),
    order_id uuid,
    order_test_id uuid NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    result_id uuid,
    reviewed_at timestamp without time zone,
    reviewed_by_id uuid,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    test_code varchar(64) NOT NULL,
    CONSTRAINT pk_lab_equipment_lookback PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_equipment_lookback_tenant_id_event_id_order_test_id ON lab_equipment_lookback (tenant_id, event_id, order_test_id);

-- [ЛІС] lab_equipment_maintenance_plan (LabEquipmentMaintenancePlan)
CREATE TABLE IF NOT EXISTS lab_equipment_maintenance_plan (
    id uuid NOT NULL,
    analyzer_id uuid,
    analyzer_type_id integer,
    checklist_json text NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    due_time varchar(5) NOT NULL,
    is_active boolean NOT NULL,
    kind varchar(32) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    period_days integer NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    sop_code varchar(64),
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_equipment_maintenance_plan PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_equipment_maintenance_plan_tenant_id ON lab_equipment_maintenance_plan (tenant_id);

-- [ЛІС] lab_equipment_passport (LabEquipmentPassport)
CREATE TABLE IF NOT EXISTS lab_equipment_passport (
    id uuid NOT NULL,
    analyzer_id uuid NOT NULL,
    commissioned_on timestamp without time zone,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    inventory_number varchar(64),
    manufacture_year integer,
    manufacturer varchar(256),
    model varchar(256),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    note varchar(2048),
    reagent_levels_json text,
    record_state integer NOT NULL DEFAULT 2,
    serial_number varchar(128),
    service_contacts varchar(1024),
    service_organization varchar(256),
    supplier varchar(256),
    tech_state varchar(16) NOT NULL,
    tech_state_at timestamp without time zone,
    tech_state_code varchar(64),
    tech_state_message varchar(1024),
    tenant_id uuid NOT NULL,
    warranty_until timestamp without time zone,
    CONSTRAINT pk_lab_equipment_passport PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_equipment_passport_tenant_id_analyzer_id ON lab_equipment_passport (tenant_id, analyzer_id);

-- [ЛІС] lab_eucast_breakpoint (LabEucastBreakpoint)
CREATE TABLE IF NOT EXISTS lab_eucast_breakpoint (
    id uuid NOT NULL,
    antibiotic_id integer NOT NULL,
    atu_mic_values varchar(64),
    atu_zone_high double precision,
    atu_zone_low double precision,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    ecoff_mic double precision,
    ecoff_zone double precision,
    eucast_version varchar(32) NOT NULL,
    guidance_notes text,
    intrinsic_resistance boolean NOT NULL,
    mic_resistant_gt double precision,
    mic_susceptible_le double precision,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    organism_id integer NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    zone_resistant_lt double precision,
    zone_susceptible_ge double precision,
    CONSTRAINT pk_lab_eucast_breakpoint PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_eucast_breakpoint_antibiotic_id ON lab_eucast_breakpoint (antibiotic_id);
CREATE INDEX IF NOT EXISTS ix_lab_eucast_breakpoint_organism_id ON lab_eucast_breakpoint (organism_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_eucast_breakpoint_tenant_id_organism_id_antibiotic_id_eucast_version ON lab_eucast_breakpoint (tenant_id, organism_id, antibiotic_id, eucast_version);

-- [ЛІС] lab_fhir_client (LabFhirClient)
CREATE TABLE IF NOT EXISTS lab_fhir_client (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_by_id uuid,
    created_on timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    payer_id uuid,
    record_state integer NOT NULL DEFAULT 2,
    scope varchar(8) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_fhir_client PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_fhir_client_tenant_id ON lab_fhir_client (tenant_id);

-- [ЛІС] lab_fhir_notification (LabFhirNotification)
CREATE TABLE IF NOT EXISTS lab_fhir_notification (
    id uuid NOT NULL,
    attempts integer NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    delivered_at timestamp without time zone,
    event_key varchar(64) NOT NULL,
    http_status integer,
    last_error varchar(512),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    next_attempt_at timestamp without time zone,
    order_id uuid NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    report_status varchar(16) NOT NULL,
    status varchar(16) NOT NULL,
    subscription_id uuid NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_fhir_notification PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_fhir_notification_tenant_id_status_next_attempt_at ON lab_fhir_notification (tenant_id, status, next_attempt_at);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_fhir_notification_tenant_id_subscription_id_order_id_event_key ON lab_fhir_notification (tenant_id, subscription_id, order_id, event_key);

-- [ЛІС] lab_fhir_service_request (LabFhirServiceRequest)
CREATE TABLE IF NOT EXISTS lab_fhir_service_request (
    id uuid NOT NULL,
    client_id uuid NOT NULL,
    codes varchar(2000) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    identifier_system varchar(256) NOT NULL,
    identifier_value varchar(256) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_id uuid NOT NULL,
    order_test_ids varchar(4000) NOT NULL,
    patient_id uuid NOT NULL,
    priority varchar(16) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    requisition varchar(256),
    revoked_at timestamp without time zone,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_fhir_service_request PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_fhir_service_request_order_id ON lab_fhir_service_request (order_id);
CREATE INDEX IF NOT EXISTS ix_lab_fhir_service_request_tenant_id_order_id ON lab_fhir_service_request (tenant_id, order_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_fhir_service_request_tenant_id_client_id_identifier_system_identifier_value ON lab_fhir_service_request (tenant_id, client_id, identifier_system, identifier_value);

-- [ЛІС] lab_fhir_subscription (LabFhirSubscription)
CREATE TABLE IF NOT EXISTS lab_fhir_subscription (
    id uuid NOT NULL,
    client_id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    criteria varchar(1024) NOT NULL,
    cursor_at timestamp without time zone NOT NULL,
    delivered_count integer NOT NULL,
    end_at timestamp without time zone,
    endpoint varchar(1024) NOT NULL,
    error varchar(512),
    headers_json varchar(4000) NOT NULL,
    last_delivered_at timestamp without time zone,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    payload varchar(64),
    reason varchar(512),
    record_state integer NOT NULL DEFAULT 2,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_fhir_subscription PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_fhir_subscription_tenant_id_status ON lab_fhir_subscription (tenant_id, status);

-- [ЛІС] lab_finance_export (LabFinanceExport)
CREATE TABLE IF NOT EXISTS lab_finance_export (
    id uuid NOT NULL,
    charges_amount numeric(18,2) NOT NULL,
    charges_count integer NOT NULL,
    confirmed_at timestamp without time zone,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    external_ref varchar(128),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    note varchar(512),
    number varchar(32) NOT NULL,
    payload_json text NOT NULL,
    payments_amount numeric(18,2) NOT NULL,
    payments_count integer NOT NULL,
    period_from timestamp without time zone NOT NULL,
    period_to timestamp without time zone NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    sent_at timestamp without time zone,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_finance_export PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_finance_export_tenant_id_number ON lab_finance_export (tenant_id, number);

-- [ЛІС] lab_fiscal_receipt (LabFiscalReceipt)
CREATE TABLE IF NOT EXISTS lab_fiscal_receipt (
    id uuid NOT NULL,
    adapter_code varchar(32) NOT NULL,
    amount numeric(18,2) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    error_text varchar(512),
    external_ref varchar(64),
    fiscal_at timestamp without time zone,
    fiscal_number varchar(64),
    kind varchar(8) NOT NULL,
    method varchar(16) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    payment_id uuid NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    register_id uuid NOT NULL,
    request_json text,
    shift_id uuid NOT NULL,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_fiscal_receipt PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_fiscal_receipt_payment_id ON lab_fiscal_receipt (payment_id);
CREATE INDEX IF NOT EXISTS ix_lab_fiscal_receipt_tenant_id_payment_id ON lab_fiscal_receipt (tenant_id, payment_id);
CREATE INDEX IF NOT EXISTS ix_lab_fiscal_receipt_tenant_id_shift_id_status ON lab_fiscal_receipt (tenant_id, shift_id, status);

-- [ЛІС] lab_fixative (LabFixative)
CREATE TABLE IF NOT EXISTS lab_fixative (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    max_hours integer NOT NULL,
    min_hours integer NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(64) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_fixative PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_fixative_tenant_id ON lab_fixative (tenant_id);

-- [ЛІС] lab_fleet_check (LabFleetCheck)
CREATE TABLE IF NOT EXISTS lab_fleet_check (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    devices_count integer NOT NULL,
    file_name varchar(256),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256),
    needs_usb_count integer NOT NULL,
    no_profile_count integer NOT NULL,
    profile_found_count integer NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    result_json text NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_fleet_check PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_fleet_check_tenant_id ON lab_fleet_check (tenant_id);

-- [ЛІС] lab_ihc_reflex_rule (LabIhcReflexRule)
CREATE TABLE IF NOT EXISTS lab_ihc_reflex_rule (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    morph_codes varchar(128) NOT NULL,
    panel varchar(256) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    topo_from varchar(8) NOT NULL,
    topo_to varchar(8) NOT NULL,
    why varchar(512),
    CONSTRAINT pk_lab_ihc_reflex_rule PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_ihc_reflex_rule_tenant_id ON lab_ihc_reflex_rule (tenant_id);

-- [ЛІС] lab_integration_exchange (LabIntegrationExchange)
CREATE TABLE IF NOT EXISTS lab_integration_exchange (
    id uuid NOT NULL,
    amount numeric(18,2),
    attempts integer NOT NULL,
    completed_at timestamp without time zone,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    entity_id varchar(64),
    entity_type varchar(32),
    external_id varchar(128),
    external_ref varchar(128),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    next_check_at timestamp without time zone,
    operation varchar(32) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    request_json text,
    response_json text,
    result_code varchar(32),
    result_text varchar(1024),
    status varchar(16) NOT NULL,
    system varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_integration_exchange PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_integration_exchange_tenant_id_external_id ON lab_integration_exchange (tenant_id, external_id);
CREATE INDEX IF NOT EXISTS ix_lab_integration_exchange_tenant_id_entity_type_entity_id ON lab_integration_exchange (tenant_id, entity_type, entity_id);
CREATE INDEX IF NOT EXISTS ix_lab_integration_exchange_tenant_id_system_status ON lab_integration_exchange (tenant_id, system, status);

-- [ЛІС] lab_interpretation_template (LabInterpretationTemplate)
CREATE TABLE IF NOT EXISTS lab_interpretation_template (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    flag_condition varchar(8) NOT NULL,
    is_active boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    second_flag_condition varchar(8),
    second_test_code varchar(64),
    second_value_from double precision,
    second_value_to double precision,
    sort_order integer NOT NULL,
    tenant_id uuid NOT NULL,
    test_code varchar(64) NOT NULL,
    text varchar(4000) NOT NULL,
    title varchar(256) NOT NULL,
    value_from double precision,
    value_to double precision,
    CONSTRAINT pk_lab_interpretation_template PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_interpretation_template_tenant_id_test_code_is_active ON lab_interpretation_template (tenant_id, test_code, is_active);

-- [ЛІС] lab_intervention_map (LabInterventionMap)
CREATE TABLE IF NOT EXISTS lab_intervention_map (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    indicator_selection_mode varchar(16) NOT NULL,
    intervention_id uuid NOT NULL,
    is_active boolean NOT NULL,
    is_pathology boolean NOT NULL,
    min_selected integer NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    note varchar(512),
    profile_id uuid,
    readiness varchar(16) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_intervention_map PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_intervention_map_intervention_id ON lab_intervention_map (intervention_id);
CREATE INDEX IF NOT EXISTS ix_lab_intervention_map_profile_id ON lab_intervention_map (profile_id);
CREATE INDEX IF NOT EXISTS ix_lab_intervention_map_tenant_id_intervention_id ON lab_intervention_map (tenant_id, intervention_id);

-- [ЛІС] lab_intervention_map_proposal (LabInterventionMapProposal)
CREATE TABLE IF NOT EXISTS lab_intervention_map_proposal (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    intervention_code varchar(64) NOT NULL,
    intervention_id uuid,
    intervention_name varchar(512),
    map_id uuid,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_id uuid,
    order_item_id uuid,
    profile_id uuid,
    proposed_at timestamp without time zone NOT NULL,
    proposed_by_id uuid,
    record_state integer NOT NULL DEFAULT 2,
    resolution_note varchar(512),
    resolved_at timestamp without time zone,
    resolved_by_id uuid,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    test_codes_json text,
    CONSTRAINT pk_lab_intervention_map_proposal PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_intervention_map_proposal_profile_id ON lab_intervention_map_proposal (profile_id);
CREATE INDEX IF NOT EXISTS ix_lab_intervention_map_proposal_tenant_id_status_intervention_code ON lab_intervention_map_proposal (tenant_id, status, intervention_code);

-- [ЛІС] lab_intervention_map_test (LabInterventionMapTest)
CREATE TABLE IF NOT EXISTS lab_intervention_map_test (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    display_order integer NOT NULL,
    is_default boolean NOT NULL,
    is_required boolean NOT NULL,
    map_id uuid NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    test_id uuid NOT NULL,
    CONSTRAINT pk_lab_intervention_map_test PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_intervention_map_test_map_id ON lab_intervention_map_test (map_id);
CREATE INDEX IF NOT EXISTS ix_lab_intervention_map_test_test_id ON lab_intervention_map_test (test_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_intervention_map_test_tenant_id_map_id_test_id ON lab_intervention_map_test (tenant_id, map_id, test_id);

-- [ЛІС] lab_invoice (LabInvoice)
CREATE TABLE IF NOT EXISTS lab_invoice (
    id uuid NOT NULL,
    amount numeric(18,2) NOT NULL,
    charge_ids_json text NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    issued_at timestamp without time zone NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    number varchar(32) NOT NULL,
    order_id uuid,
    paid_at timestamp without time zone,
    payer_id uuid NOT NULL,
    period_from timestamp without time zone,
    period_to timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_invoice PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_invoice_payer_id ON lab_invoice (payer_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_invoice_tenant_id_number ON lab_invoice (tenant_id, number);

-- [ЛІС] lab_isolate (LabIsolate)
CREATE TABLE IF NOT EXISTS lab_isolate (
    id uuid NOT NULL,
    colony_morphology text,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    culture_order_id uuid NOT NULL,
    is_clinically_significant boolean NOT NULL,
    isolate_number integer NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    organism_id integer NOT NULL,
    quantitative_count varchar(64),
    record_state integer NOT NULL DEFAULT 2,
    resistance_phenotypes varchar(128),
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_isolate PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_isolate_culture_order_id ON lab_isolate (culture_order_id);
CREATE INDEX IF NOT EXISTS ix_lab_isolate_organism_id ON lab_isolate (organism_id);
CREATE INDEX IF NOT EXISTS ix_lab_isolate_tenant_id ON lab_isolate (tenant_id);

-- [ЛІС] lab_kpi_daily (LabKpiDaily)
CREATE TABLE IF NOT EXISTS lab_kpi_daily (
    id uuid NOT NULL,
    cnt integer NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    day timestamp without time zone NOT NULL,
    dim varchar(128) NOT NULL,
    dim2 varchar(64) NOT NULL,
    metric varchar(16) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    sum_value double precision NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_kpi_daily PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_kpi_daily_tenant_id_metric_day ON lab_kpi_daily (tenant_id, metric, day);

-- [ЛІС] lab_label_template (LabLabelTemplate)
CREATE TABLE IF NOT EXISTS lab_label_template (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    division_id uuid,
    dpi integer NOT NULL,
    fields_json text NOT NULL,
    height_mm double precision NOT NULL,
    is_active boolean NOT NULL,
    is_default boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(128) NOT NULL,
    printer_language varchar(8) NOT NULL,
    printer_name varchar(128),
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    width_mm double precision NOT NULL,
    CONSTRAINT pk_lab_label_template PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_label_template_tenant_id_division_id ON lab_label_template (tenant_id, division_id);

-- [ЛІС] lab_mail_attachment (LabMailAttachment)
CREATE TABLE IF NOT EXISTS lab_mail_attachment (
    id uuid NOT NULL,
    card_id uuid NOT NULL,
    content bytea NOT NULL,
    content_type varchar(128) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    file_name varchar(256) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    sha256 varchar(64) NOT NULL,
    size_bytes bigint NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_mail_attachment PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_mail_attachment_card_id ON lab_mail_attachment (card_id);
CREATE INDEX IF NOT EXISTS ix_lab_mail_attachment_tenant_id ON lab_mail_attachment (tenant_id);

-- [ЛІС] lab_mail_card (LabMailCard)
CREATE TABLE IF NOT EXISTS lab_mail_card (
    id uuid NOT NULL,
    assignee_id uuid,
    body_text text,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    from_address varchar(256) NOT NULL,
    from_name varchar(256),
    message_id varchar(256) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    note varchar(512),
    number varchar(32) NOT NULL,
    order_id uuid,
    payer_id uuid,
    received_at timestamp without time zone NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    status varchar(16) NOT NULL,
    subject varchar(512) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_mail_card PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_mail_card_tenant_id_message_id ON lab_mail_card (tenant_id, message_id);
CREATE INDEX IF NOT EXISTS ix_lab_mail_card_tenant_id_status_received_at ON lab_mail_card (tenant_id, status, received_at);

-- [ЛІС] lab_mail_reply (LabMailReply)
CREATE TABLE IF NOT EXISTS lab_mail_reply (
    id uuid NOT NULL,
    body text NOT NULL,
    card_id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    error varchar(1024),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    sent_at timestamp without time zone NOT NULL,
    sent_by_id uuid,
    status varchar(16) NOT NULL,
    subject varchar(512) NOT NULL,
    tenant_id uuid NOT NULL,
    to_address varchar(256) NOT NULL,
    CONSTRAINT pk_lab_mail_reply PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_mail_reply_card_id ON lab_mail_reply (card_id);
CREATE INDEX IF NOT EXISTS ix_lab_mail_reply_tenant_id ON lab_mail_reply (tenant_id);

-- [ЛІС] lab_method_type (LabMethodType)
CREATE TABLE IF NOT EXISTS lab_method_type (
    id integer NOT NULL,
    code varchar(64) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    CONSTRAINT pk_lab_method_type PRIMARY KEY (id)
);

-- [ЛІС] lab_method_validation (LabMethodValidation)
CREATE TABLE IF NOT EXISTS lab_method_validation (
    id uuid NOT NULL,
    analyzer_id uuid,
    comparability_study_id uuid,
    completed_at timestamp without time zone,
    conclusion varchar(2000),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    kind varchar(16) NOT NULL,
    method_name varchar(256),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    parameters_json text NOT NULL,
    reagent_lot_id uuid,
    record_state integer NOT NULL DEFAULT 2,
    started_at timestamp without time zone NOT NULL,
    status varchar(16) NOT NULL,
    subject varchar(32) NOT NULL,
    tenant_id uuid NOT NULL,
    test_code varchar(64) NOT NULL,
    CONSTRAINT pk_lab_method_validation PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_method_validation_tenant_id_test_code_analyzer_id_status ON lab_method_validation (tenant_id, test_code, analyzer_id, status);

-- [ЛІС] lab_micro_code_map (LabMicroCodeMap)
CREATE TABLE IF NOT EXISTS lab_micro_code_map (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    disk_content varchar(16),
    external_code varchar(64) NOT NULL,
    kind varchar(16) NOT NULL,
    lis_code varchar(128) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    note varchar(256),
    record_state integer NOT NULL DEFAULT 2,
    scope varchar(32) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_micro_code_map PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_micro_code_map_tenant_id_scope_kind_external_code ON lab_micro_code_map (tenant_id, scope, kind, external_code);
CREATE INDEX IF NOT EXISTS ix_lab_micro_code_map_tenant_id_scope_kind_lis_code ON lab_micro_code_map (tenant_id, scope, kind, lis_code);

-- [ЛІС] lab_micro_expert_rule (LabMicroExpertRule)
CREATE TABLE IF NOT EXISTS lab_micro_expert_rule (
    id uuid NOT NULL,
    action varchar(16) NOT NULL,
    code varchar(32) NOT NULL,
    comment varchar(1024),
    condition_antibiotic_code varchar(64),
    condition_interpretation varchar(4),
    condition_phenotype varchar(16),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    eucast_version varchar(32) NOT NULL,
    infer_untested boolean NOT NULL,
    is_active boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(512) NOT NULL,
    organism_codes varchar(512),
    organism_group varchar(32),
    priority integer NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    target_antibiotic_codes varchar(1024) NOT NULL,
    target_category varchar(4),
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_micro_expert_rule PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_micro_expert_rule_tenant_id_code ON lab_micro_expert_rule (tenant_id, code);

-- [ЛІС] lab_micro_infection_locus (LabMicroInfectionLocus)
CREATE TABLE IF NOT EXISTS lab_micro_infection_locus (
    id uuid NOT NULL,
    code varchar(32) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_micro_infection_locus PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_micro_infection_locus_tenant_id_code ON lab_micro_infection_locus (tenant_id, code);

-- [ЛІС] lab_micro_instrument_profile (LabMicroInstrumentProfile)
CREATE TABLE IF NOT EXISTS lab_micro_instrument_profile (
    id uuid NOT NULL,
    code varchar(32) NOT NULL,
    columns_json text NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    data_kind varchar(16) NOT NULL,
    delimiter varchar(4) NOT NULL,
    format varchar(8) NOT NULL,
    is_active boolean NOT NULL,
    min_score double precision,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    vendor varchar(16) NOT NULL,
    CONSTRAINT pk_lab_micro_instrument_profile PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_micro_instrument_profile_tenant_id_code ON lab_micro_instrument_profile (tenant_id, code);

-- [ЛІС] lab_micro_organism (LabMicroOrganism)
CREATE TABLE IF NOT EXISTS lab_micro_organism (
    id integer NOT NULL,
    alert_critical_organism boolean NOT NULL,
    code varchar(64) NOT NULL,
    common_name varchar(256),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    gram_stain varchar(16),
    is_active boolean NOT NULL,
    is_opportunistic boolean NOT NULL,
    is_pathogen boolean NOT NULL,
    kingdom varchar(16) NOT NULL,
    latin_name varchar(256) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    morphology varchar(32),
    record_state integer NOT NULL DEFAULT 2,
    CONSTRAINT pk_lab_micro_organism PRIMARY KEY (id)
);

-- [ЛІС] lab_migration_map (LabMigrationMap)
CREATE TABLE IF NOT EXISTS lab_migration_map (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    entity_type varchar(32) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    run_id uuid,
    source_key varchar(128) NOT NULL,
    source_system varchar(32) NOT NULL,
    target_id uuid NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_migration_map PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_migration_map_tenant_id_source_system_entity_type_source_key ON lab_migration_map (tenant_id, source_system, entity_type, source_key);

-- [ЛІС] lab_migration_run (LabMigrationRun)
CREATE TABLE IF NOT EXISTS lab_migration_run (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    file_name varchar(256),
    finished_at timestamp without time zone,
    initiated_by varchar(64),
    mode varchar(16) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    report_json text NOT NULL,
    source_sha256 varchar(64) NOT NULL,
    source_system varchar(32) NOT NULL,
    started_at timestamp without time zone NOT NULL,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    totals_json text NOT NULL,
    CONSTRAINT pk_lab_migration_run PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_migration_run_tenant_id_started_at ON lab_migration_run (tenant_id, started_at);

-- [ЛІС] lab_mis_event_log (LabMisEventLog)
CREATE TABLE IF NOT EXISTS lab_mis_event_log (
    id uuid NOT NULL,
    at timestamp without time zone NOT NULL,
    attempts integer NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    delivered_at timestamp without time zone,
    event varchar(64) NOT NULL,
    http_status integer,
    last_error varchar(1024),
    locked_by varchar(96),
    locked_until timestamp without time zone,
    mis_referral_id uuid,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    next_attempt_at timestamp without time zone,
    order_id uuid,
    payload text,
    record_state integer NOT NULL DEFAULT 2,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    updated_at timestamp without time zone,
    CONSTRAINT pk_lab_mis_event_log PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_mis_event_log_tenant_id_order_id_at ON lab_mis_event_log (tenant_id, order_id, at);
CREATE INDEX IF NOT EXISTS ix_lab_mis_event_log_tenant_id_status_next_attempt_at ON lab_mis_event_log (tenant_id, status, next_attempt_at);

-- [ЛІС] lab_mis_referral_occurrence (LabMisReferralOccurrence)
CREATE TABLE IF NOT EXISTS lab_mis_referral_occurrence (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    error varchar(1024),
    generated_at timestamp without time zone,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    no integer NOT NULL,
    order_id uuid,
    planned_at timestamp without time zone NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    schedule_id uuid NOT NULL,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_mis_referral_occurrence PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_mis_referral_occurrence_schedule_id ON lab_mis_referral_occurrence (schedule_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_mis_referral_occurrence_tenant_id_schedule_id_no ON lab_mis_referral_occurrence (tenant_id, schedule_id, no);
CREATE INDEX IF NOT EXISTS ix_lab_mis_referral_occurrence_tenant_id_status_planned_at ON lab_mis_referral_occurrence (tenant_id, status, planned_at);

-- [ЛІС] lab_mis_referral_schedule (LabMisReferralSchedule)
CREATE TABLE IF NOT EXISTS lab_mis_referral_schedule (
    id uuid NOT NULL,
    cancel_reason varchar(512),
    cancelled_at timestamp without time zone,
    count integer NOT NULL,
    created_by uuid NOT NULL,
    created_by_id uuid,
    created_on timestamp without time zone NOT NULL,
    department_id uuid,
    first_at timestamp without time zone NOT NULL,
    interval_hours integer NOT NULL,
    mis_referral_id uuid NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    package_code varchar(64),
    patient_id uuid NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    referral_number varchar(64),
    request_json text NOT NULL,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_mis_referral_schedule PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_mis_referral_schedule_tenant_id_mis_referral_id ON lab_mis_referral_schedule (tenant_id, mis_referral_id);

-- [ЛІС] lab_monitoring_alert (LabMonitoringAlert)
CREATE TABLE IF NOT EXISTS lab_monitoring_alert (
    id uuid NOT NULL,
    acknowledged_at timestamp without time zone,
    acknowledged_by_id uuid,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    kind varchar(32) NOT NULL,
    last_seen_at timestamp without time zone NOT NULL,
    message varchar(1024) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    notified_at timestamp without time zone,
    notify_error varchar(512),
    notify_status varchar(16),
    object_id uuid NOT NULL,
    object_name varchar(256),
    raised_at timestamp without time zone NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    resolved_at timestamp without time zone,
    severity varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    value bigint,
    CONSTRAINT pk_lab_monitoring_alert PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_monitoring_alert_tenant_id_raised_at ON lab_monitoring_alert (tenant_id, raised_at);
CREATE INDEX IF NOT EXISTS ix_lab_monitoring_alert_tenant_id_kind_object_id_resolved_at ON lab_monitoring_alert (tenant_id, kind, object_id, resolved_at);

-- [ЛІС] lab_nonconformity (LabNonconformity)
CREATE TABLE IF NOT EXISTS lab_nonconformity (
    id uuid NOT NULL,
    action_not_required_reason varchar(2000),
    action_required boolean,
    analysis_method varchar(16),
    analyzer_id uuid,
    category varchar(24),
    closed_at timestamp without time zone,
    corrective_action varchar(4000),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    description varchar(4000) NOT NULL,
    detected_at timestamp without time zone NOT NULL,
    detected_by_id uuid,
    division_id uuid,
    due_date timestamp without time zone,
    effectiveness_check_due timestamp without time zone,
    effectiveness_note varchar(4000),
    immediate_correction varchar(4000),
    impact_on_issued varchar(8),
    ishikawa_category varchar(16),
    lockout_id uuid,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    number varchar(32) NOT NULL,
    occurrence_count integer NOT NULL,
    order_id uuid,
    process_step varchar(24),
    record_state integer NOT NULL DEFAULT 2,
    recurrence_risk varchar(8),
    related_ref varchar(160),
    responsible_id uuid,
    result_id uuid,
    root_cause varchar(4000),
    sample_barcode varchar(64),
    sample_id uuid,
    severity varchar(16) NOT NULL,
    source varchar(32) NOT NULL,
    source_ref varchar(160),
    stage varchar(32) NOT NULL,
    status varchar(24) NOT NULL,
    tenant_id uuid NOT NULL,
    test_code varchar(64),
    verified_at timestamp without time zone,
    verified_by_id uuid,
    CONSTRAINT pk_lab_nonconformity PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_nonconformity_tenant_id_detected_at ON lab_nonconformity (tenant_id, detected_at);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_nonconformity_tenant_id_number ON lab_nonconformity (tenant_id, number);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_nonconformity_tenant_id_source_source_ref ON lab_nonconformity (tenant_id, source, source_ref);
CREATE INDEX IF NOT EXISTS ix_lab_nonconformity_tenant_id_status_due_date ON lab_nonconformity (tenant_id, status, due_date);

-- [ЛІС] lab_nonconformity_action (LabNonconformityAction)
CREATE TABLE IF NOT EXISTS lab_nonconformity_action (
    id uuid NOT NULL,
    comment varchar(2000),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    description varchar(4000) NOT NULL,
    done_at timestamp without time zone,
    done_by_id uuid,
    due_date timestamp without time zone,
    evidence_content bytea,
    evidence_content_type varchar(128),
    evidence_file_name varchar(256),
    evidence_sha256 varchar(64),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    no integer NOT NULL,
    nonconformity_id uuid NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    reminded_at timestamp without time zone,
    responsible_id uuid,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_nonconformity_action PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_nonconformity_action_tenant_id_nonconformity_id_no ON lab_nonconformity_action (tenant_id, nonconformity_id, no);
CREATE INDEX IF NOT EXISTS ix_lab_nonconformity_action_tenant_id_responsible_id_status_due_date ON lab_nonconformity_action (tenant_id, responsible_id, status, due_date);

-- [ЛІС] lab_notify_channel (LabNotifyChannel)
CREATE TABLE IF NOT EXISTS lab_notify_channel (
    id uuid NOT NULL,
    channel varchar(16) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_enabled boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_notify_channel PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_notify_channel_tenant_id_channel ON lab_notify_channel (tenant_id, channel);

-- [ЛІС] lab_notify_template (LabNotifyTemplate)
CREATE TABLE IF NOT EXISTS lab_notify_template (
    id uuid NOT NULL,
    attach_report boolean NOT NULL,
    body varchar(4000) NOT NULL,
    code varchar(32) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    kind varchar(8) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    subject varchar(256),
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_notify_template PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_notify_template_tenant_id_code_kind ON lab_notify_template (tenant_id, code, kind);

-- [ЛІС] lab_numerator (LabNumerator)
CREATE TABLE IF NOT EXISTS lab_numerator (
    tenant_id uuid NOT NULL,
    code varchar(64) NOT NULL,
    mask varchar(64) NOT NULL,
    modified_on timestamp without time zone,
    name varchar(128) NOT NULL,
    reset_by_period boolean NOT NULL,
    CONSTRAINT pk_lab_numerator PRIMARY KEY (tenant_id, code)
);
CREATE INDEX IF NOT EXISTS ix_lab_numerator_tenant_id ON lab_numerator (tenant_id);

-- [ЛІС] lab_offline_sync (LabOfflineSync)
CREATE TABLE IF NOT EXISTS lab_offline_sync (
    id uuid NOT NULL,
    client_id uuid NOT NULL,
    client_time timestamp without time zone,
    conflict_code varchar(32),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    device_id varchar(128),
    message varchar(1024),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_id uuid,
    order_number varchar(64),
    payload_json text,
    received_at timestamp without time zone NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    resolution_note varchar(1024),
    resolved_at timestamp without time zone,
    resolved_by_id uuid,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_offline_sync PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_offline_sync_tenant_id_client_id ON lab_offline_sync (tenant_id, client_id);
CREATE INDEX IF NOT EXISTS ix_lab_offline_sync_tenant_id_status_received_at ON lab_offline_sync (tenant_id, status, received_at);

-- [ЛІС] lab_order (LabOrder)
CREATE TABLE IF NOT EXISTS lab_order (
    id uuid NOT NULL,
    anonymous_code varchar(32),
    anonymous_issued_at timestamp without time zone,
    anonymous_pin_failures integer NOT NULL,
    anonymous_pin_hash varchar(128),
    anonymous_pin_locked_at timestamp without time zone,
    authorization_number varchar(64),
    backdated_reason varchar(512),
    bed varchar(32),
    cancel_reason varchar(512),
    cancel_reason_code varchar(64),
    case_no varchar(32),
    clinical_notes text,
    completed_at timestamp without time zone,
    created_by uuid NOT NULL,
    created_by_id uuid,
    created_on timestamp without time zone NOT NULL,
    department_id uuid,
    diagnostic_report_id uuid,
    discount_amount numeric(18,2) NOT NULL,
    distributed_at timestamp without time zone,
    distributed_by_id uuid,
    distribution_status varchar(16) NOT NULL DEFAULT 'NONE',
    doctor_id uuid,
    ehealth_referral_id uuid,
    ehealth_status varchar(32) NOT NULL DEFAULT 'NOT_SENT',
    icd10_code varchar(16),
    insurance_policy_number varchar(64),
    is_anonymous boolean NOT NULL,
    is_backdated boolean NOT NULL,
    is_pregnant boolean NOT NULL,
    is_urgent_cito boolean NOT NULL,
    lab_department varchar(16),
    limit_excess_amount numeric(18,2) NOT NULL,
    menstrual_phase varchar(32),
    mis_hospitalization_id uuid,
    mis_operation_id uuid,
    mis_referral_id uuid,
    mis_referral_number varchar(64),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_datetime timestamp without time zone NOT NULL,
    order_number varchar(32) NOT NULL,
    package_changed_by_doctor boolean NOT NULL,
    package_code varchar(64),
    package_name varchar(256),
    paid_amount numeric(18,2) NOT NULL,
    paper_referral_id uuid,
    pathology_kind varchar(16),
    patient_amount numeric(18,2) NOT NULL,
    patient_id uuid NOT NULL,
    patient_insurance_id uuid,
    payer_amount numeric(18,2) NOT NULL,
    payer_id uuid,
    planned_collection_at timestamp without time zone,
    pregnancy_week integer,
    publish_pending boolean NOT NULL,
    published_at timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    referral_context varchar(16),
    referral_type varchar(16) NOT NULL,
    referrer_doctor_name varchar(256),
    referrer_number varchar(64),
    referrer_organization_edrpou varchar(16),
    referrer_organization_name varchar(256),
    released_at timestamp without time zone,
    released_by_id uuid,
    repeat_of_order_id uuid,
    requester_id uuid,
    requesting_department_name varchar(256),
    room varchar(32),
    sla_breached_at timestamp without time zone,
    sla_due_at timestamp without time zone,
    sla_minutes integer,
    status varchar(32) NOT NULL,
    tenant_id uuid NOT NULL,
    total_price numeric(18,2) NOT NULL,
    verify_token varchar(128),
    ward varchar(32),
    CONSTRAINT pk_lab_order PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_order_department_id ON lab_order (department_id);
CREATE INDEX IF NOT EXISTS ix_lab_order_diagnostic_report_id ON lab_order (diagnostic_report_id);
CREATE INDEX IF NOT EXISTS ix_lab_order_doctor_id ON lab_order (doctor_id);
CREATE INDEX IF NOT EXISTS ix_lab_order_ehealth_referral_id ON lab_order (ehealth_referral_id);
CREATE INDEX IF NOT EXISTS ix_lab_order_paper_referral_id ON lab_order (paper_referral_id);
CREATE INDEX IF NOT EXISTS ix_lab_order_patient_id ON lab_order (patient_id);
CREATE INDEX IF NOT EXISTS ix_lab_order_payer_id ON lab_order (payer_id);
CREATE INDEX IF NOT EXISTS ix_lab_order_requester_id ON lab_order (requester_id);
CREATE INDEX IF NOT EXISTS ix_lab_order_verify_token ON lab_order (verify_token);
CREATE INDEX IF NOT EXISTS ix_lab_order_tenant_id_lab_department ON lab_order (tenant_id, lab_department);
CREATE INDEX IF NOT EXISTS ix_lab_order_tenant_id_mis_referral_id ON lab_order (tenant_id, mis_referral_id);
CREATE INDEX IF NOT EXISTS ix_lab_order_tenant_id_order_datetime ON lab_order (tenant_id, order_datetime);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_order_tenant_id_order_number ON lab_order (tenant_id, order_number);
CREATE INDEX IF NOT EXISTS ix_lab_order_tenant_id_referral_type ON lab_order (tenant_id, referral_type);
CREATE INDEX IF NOT EXISTS ix_lab_order_tenant_id_status ON lab_order (tenant_id, status);
CREATE INDEX IF NOT EXISTS ix_lab_order_tenant_id_patient_id_order_datetime ON lab_order (tenant_id, patient_id, order_datetime);

-- [ЛІС] lab_order_attachment (LabOrderAttachment)
CREATE TABLE IF NOT EXISTS lab_order_attachment (
    id uuid NOT NULL,
    content bytea NOT NULL,
    content_type varchar(128) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    file_name varchar(256) NOT NULL,
    kind varchar(32) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_id uuid NOT NULL,
    performer_id uuid,
    record_state integer NOT NULL DEFAULT 2,
    send_out_id uuid,
    sha256 varchar(64) NOT NULL,
    size_bytes bigint NOT NULL,
    slide_id uuid,
    tenant_id uuid NOT NULL,
    visible_to_patient boolean NOT NULL,
    CONSTRAINT pk_lab_order_attachment PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_order_attachment_order_id ON lab_order_attachment (order_id);
CREATE INDEX IF NOT EXISTS ix_lab_order_attachment_tenant_id ON lab_order_attachment (tenant_id);

-- [ЛІС] lab_order_charge (LabOrderCharge)
CREATE TABLE IF NOT EXISTS lab_order_charge (
    id uuid NOT NULL,
    amount numeric(18,2) NOT NULL,
    code varchar(64) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    export_batch_id uuid,
    is_not_covered boolean NOT NULL,
    is_patient_choice boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(512) NOT NULL,
    order_id uuid NOT NULL,
    package_id uuid,
    patient_amount numeric(18,2) NOT NULL,
    payer_amount numeric(18,2) NOT NULL,
    payer_id uuid NOT NULL,
    payer_kind varchar(16) NOT NULL,
    price_list_id uuid,
    profile_id uuid,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    test_id uuid,
    CONSTRAINT pk_lab_order_charge PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_order_charge_order_id ON lab_order_charge (order_id);
CREATE INDEX IF NOT EXISTS ix_lab_order_charge_payer_id ON lab_order_charge (payer_id);
CREATE INDEX IF NOT EXISTS ix_lab_order_charge_tenant_id ON lab_order_charge (tenant_id);

-- [ЛІС] lab_order_consent (LabOrderConsent)
CREATE TABLE IF NOT EXISTS lab_order_consent (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    document_ref varchar(128),
    granted boolean NOT NULL,
    method varchar(16) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_id uuid NOT NULL,
    recipient_kind varchar(16) NOT NULL,
    recipient_name varchar(256),
    record_state integer NOT NULL DEFAULT 2,
    recorded_at timestamp without time zone NOT NULL,
    recorded_by_id uuid,
    revoked_at timestamp without time zone,
    revoked_by_id uuid,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_order_consent PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_order_consent_order_id ON lab_order_consent (order_id);
CREATE INDEX IF NOT EXISTS ix_lab_order_consent_tenant_id_order_id_recipient_kind ON lab_order_consent (tenant_id, order_id, recipient_kind);

-- [ЛІС] lab_order_discount (LabOrderDiscount)
CREATE TABLE IF NOT EXISTS lab_order_discount (
    id uuid NOT NULL,
    amount numeric(18,2) NOT NULL,
    code varchar(32),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    discount_id uuid,
    document_number varchar(64),
    fixed_amount numeric(18,2),
    granted_at timestamp without time zone NOT NULL,
    granted_by_id uuid,
    is_active boolean NOT NULL,
    kind varchar(16) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    order_id uuid NOT NULL,
    percent numeric(18,2),
    reason varchar(512),
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_order_discount PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_order_discount_tenant_id_order_id_is_active ON lab_order_discount (tenant_id, order_id, is_active);

-- [ЛІС] lab_order_favorite (LabOrderFavorite)
CREATE TABLE IF NOT EXISTS lab_order_favorite (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    display_order integer NOT NULL,
    employee_id uuid NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(128) NOT NULL,
    profile_ids_json text NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    test_ids_json text NOT NULL,
    CONSTRAINT pk_lab_order_favorite PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_order_favorite_tenant_id_employee_id ON lab_order_favorite (tenant_id, employee_id);

-- [ЛІС] lab_order_item (LabOrderItem)
CREATE TABLE IF NOT EXISTS lab_order_item (
    id uuid NOT NULL,
    comment varchar(1024),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    display_order integer NOT NULL,
    ehealth_service_request_id uuid,
    intervention_code varchar(64),
    intervention_id uuid,
    intervention_name varchar(512),
    is_cito boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_id uuid NOT NULL,
    package_item_no integer,
    profile_id uuid,
    record_state integer NOT NULL DEFAULT 2,
    selection_mode varchar(16) NOT NULL,
    selection_source varchar(32) NOT NULL,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_order_item PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_order_item_intervention_id ON lab_order_item (intervention_id);
CREATE INDEX IF NOT EXISTS ix_lab_order_item_order_id ON lab_order_item (order_id);
CREATE INDEX IF NOT EXISTS ix_lab_order_item_profile_id ON lab_order_item (profile_id);
CREATE INDEX IF NOT EXISTS ix_lab_order_item_tenant_id_intervention_id ON lab_order_item (tenant_id, intervention_id);
CREATE INDEX IF NOT EXISTS ix_lab_order_item_tenant_id_order_id ON lab_order_item (tenant_id, order_id);
CREATE INDEX IF NOT EXISTS ix_lab_order_item_tenant_id_profile_id ON lab_order_item (tenant_id, profile_id);

-- [ЛІС] lab_order_item_indicator (LabOrderItemIndicator)
CREATE TABLE IF NOT EXISTS lab_order_item_indicator (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_auto_added boolean NOT NULL,
    is_required boolean NOT NULL,
    is_selected boolean NOT NULL,
    item_id uuid NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_test_id uuid,
    record_state integer NOT NULL DEFAULT 2,
    selected_by varchar(32),
    selected_on timestamp without time zone,
    tenant_id uuid NOT NULL,
    test_code varchar(64) NOT NULL,
    test_id uuid NOT NULL,
    CONSTRAINT pk_lab_order_item_indicator PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_order_item_indicator_item_id ON lab_order_item_indicator (item_id);
CREATE INDEX IF NOT EXISTS ix_lab_order_item_indicator_tenant_id_item_id ON lab_order_item_indicator (tenant_id, item_id);

-- [ЛІС] lab_order_sample (LabOrderSample)
CREATE TABLE IF NOT EXISTS lab_order_sample (
    id uuid NOT NULL,
    barcode varchar(32) NOT NULL,
    biomaterial_type_id integer NOT NULL,
    cold_chain_note varchar(256),
    collect_checklist_json text,
    collected_at timestamp without time zone,
    collected_by_id uuid,
    collection_point_id uuid,
    container_type varchar(64),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    current_stage varchar(32),
    derivation_index integer NOT NULL,
    derivation_type varchar(16) NOT NULL,
    external_barcode varchar(64),
    external_barcode_at timestamp without time zone,
    external_barcode_by_id uuid,
    group_numb integer NOT NULL,
    is_clotted boolean NOT NULL,
    is_cold_chain_violated boolean NOT NULL,
    is_hemolyzed boolean NOT NULL,
    is_icteric boolean NOT NULL,
    is_insufficient_volume boolean NOT NULL,
    is_lipemic boolean NOT NULL,
    is_reserve_barcode boolean NOT NULL,
    lab_section_id uuid,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_id uuid NOT NULL,
    parent_sample_id uuid,
    patient_id_method varchar(32),
    plan_reasons varchar(128),
    receipt_temperature_c double precision,
    received_at timestamp without time zone,
    received_by_id uuid,
    record_state integer NOT NULL DEFAULT 2,
    reject_reason varchar(512),
    reject_reason_code varchar(64),
    status varchar(32) NOT NULL,
    tenant_id uuid NOT NULL,
    tube_type_id integer NOT NULL,
    volume_ml double precision,
    CONSTRAINT pk_lab_order_sample PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_order_sample_biomaterial_type_id ON lab_order_sample (biomaterial_type_id);
CREATE INDEX IF NOT EXISTS ix_lab_order_sample_lab_section_id ON lab_order_sample (lab_section_id);
CREATE INDEX IF NOT EXISTS ix_lab_order_sample_order_id ON lab_order_sample (order_id);
CREATE INDEX IF NOT EXISTS ix_lab_order_sample_parent_sample_id ON lab_order_sample (parent_sample_id);
CREATE INDEX IF NOT EXISTS ix_lab_order_sample_tube_type_id ON lab_order_sample (tube_type_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_order_sample_tenant_id_barcode ON lab_order_sample (tenant_id, barcode);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_order_sample_tenant_id_external_barcode ON lab_order_sample (tenant_id, external_barcode);

-- [ЛІС] lab_order_test (LabOrderTest)
CREATE TABLE IF NOT EXISTS lab_order_test (
    id uuid NOT NULL,
    analysis_start_source varchar(16),
    analysis_started_at timestamp without time zone,
    assigned_analyzer_id uuid,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    dilution_factor double precision,
    display_order integer NOT NULL,
    distributed_at timestamp without time zone,
    distributed_by_id uuid,
    enqueued_on timestamp without time zone,
    is_reflex boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_id uuid NOT NULL,
    order_item_id uuid,
    performer_id uuid,
    planned_method_code varchar(64),
    planned_ready_at timestamp without time zone,
    profile_id uuid,
    record_state integer NOT NULL DEFAULT 2,
    reflex_from_test_id uuid,
    reflex_needs_confirmation boolean NOT NULL,
    reject_reason varchar(512),
    released_at timestamp without time zone,
    rerun_count integer NOT NULL,
    routed_by varchar(8),
    routing_status varchar(16),
    sample_id uuid,
    status varchar(32) NOT NULL,
    tenant_id uuid NOT NULL,
    test_code varchar(64) NOT NULL,
    test_id uuid NOT NULL,
    test_name varchar(256) NOT NULL,
    CONSTRAINT pk_lab_order_test PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_order_test_assigned_analyzer_id ON lab_order_test (assigned_analyzer_id);
CREATE INDEX IF NOT EXISTS ix_lab_order_test_order_id ON lab_order_test (order_id);
CREATE INDEX IF NOT EXISTS ix_lab_order_test_performer_id ON lab_order_test (performer_id);
CREATE INDEX IF NOT EXISTS ix_lab_order_test_profile_id ON lab_order_test (profile_id);
CREATE INDEX IF NOT EXISTS ix_lab_order_test_sample_id ON lab_order_test (sample_id);
CREATE INDEX IF NOT EXISTS ix_lab_order_test_test_id ON lab_order_test (test_id);
CREATE INDEX IF NOT EXISTS ix_lab_order_test_tenant_id_released_at ON lab_order_test (tenant_id, released_at);
CREATE INDEX IF NOT EXISTS ix_lab_order_test_tenant_id_status ON lab_order_test (tenant_id, status);
CREATE INDEX IF NOT EXISTS ix_lab_order_test_tenant_id_test_code ON lab_order_test (tenant_id, test_code);
CREATE INDEX IF NOT EXISTS ix_lab_order_test_tenant_id_assigned_analyzer_id_status ON lab_order_test (tenant_id, assigned_analyzer_id, status);

-- [ЛІС] lab_panic_call (LabPanicCall)
CREATE TABLE IF NOT EXISTS lab_panic_call (
    id uuid NOT NULL,
    alert_id uuid,
    call_method varchar(8),
    call_started_at timestamp without time zone,
    comments varchar(1024),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    department varchar(256),
    doctor_notified_name varchar(256) NOT NULL,
    is_late boolean NOT NULL,
    method varchar(16) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    notified_at timestamp without time zone NOT NULL,
    notified_by_id uuid NOT NULL,
    order_id uuid NOT NULL,
    patient_name varchar(256) NOT NULL,
    phone varchar(32) NOT NULL,
    readback_confirmed boolean NOT NULL,
    recipient_employee_id uuid,
    recipient_role varchar(24),
    record_state integer NOT NULL DEFAULT 2,
    recorded_at timestamp without time zone,
    result_id uuid NOT NULL,
    tenant_id uuid NOT NULL,
    test_code varchar(64) NOT NULL,
    value varchar(64) NOT NULL,
    CONSTRAINT pk_lab_panic_call PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_panic_call_tenant_id ON lab_panic_call (tenant_id);

-- [ЛІС] lab_partner_access (LabPartnerAccess)
CREATE TABLE IF NOT EXISTS lab_partner_access (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    expires_at timestamp without time zone NOT NULL,
    issued_by_id uuid,
    issued_to varchar(256),
    key_hash varchar(64) NOT NULL,
    key_hint varchar(8) NOT NULL,
    kind varchar(16) NOT NULL,
    last_used_at timestamp without time zone,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    revoked_at timestamp without time zone,
    revoked_by_id uuid,
    subject_id uuid NOT NULL,
    subject_name varchar(256) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_partner_access PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_partner_access_key_hash ON lab_partner_access (key_hash);
CREATE INDEX IF NOT EXISTS ix_lab_partner_access_tenant_id_kind_subject_id ON lab_partner_access (tenant_id, kind, subject_id);

-- [ЛІС] lab_path_archive_task (LabPathArchiveTask)
CREATE TABLE IF NOT EXISTS lab_path_archive_task (
    id uuid NOT NULL,
    assignee_role varchar(16) NOT NULL,
    block_id uuid NOT NULL,
    close_note varchar(512),
    closed_at timestamp without time zone,
    closed_by_id uuid,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    due_back timestamp without time zone,
    issue_id uuid NOT NULL,
    kind varchar(32) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_id uuid NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    text varchar(512) NOT NULL,
    CONSTRAINT pk_lab_path_archive_task PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_path_archive_task_tenant_id_status ON lab_path_archive_task (tenant_id, status);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_path_archive_task_tenant_id_issue_id_kind ON lab_path_archive_task (tenant_id, issue_id, kind);

-- [ЛІС] lab_path_block (LabPathBlock)
CREATE TABLE IF NOT EXISTS lab_path_block (
    id uuid NOT NULL,
    barcode varchar(32) NOT NULL,
    code varchar(16) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_external boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    object_id uuid NOT NULL,
    order_id uuid NOT NULL,
    pieces integer NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    room_id uuid,
    stage varchar(16),
    status varchar(16) NOT NULL,
    storage_location varchar(128),
    tenant_id uuid NOT NULL,
    track varchar(16) NOT NULL,
    CONSTRAINT pk_lab_path_block PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_path_block_object_id ON lab_path_block (object_id);
CREATE INDEX IF NOT EXISTS ix_lab_path_block_room_id ON lab_path_block (room_id);
CREATE INDEX IF NOT EXISTS ix_lab_path_block_tenant_id_barcode ON lab_path_block (tenant_id, barcode);
CREATE INDEX IF NOT EXISTS ix_lab_path_block_tenant_id_object_id ON lab_path_block (tenant_id, object_id);
CREATE INDEX IF NOT EXISTS ix_lab_path_block_tenant_id_order_id ON lab_path_block (tenant_id, order_id);
CREATE INDEX IF NOT EXISTS ix_lab_path_block_tenant_id_room_id ON lab_path_block (tenant_id, room_id);

-- [ЛІС] lab_path_cito_notice (LabPathCitoNotice)
CREATE TABLE IF NOT EXISTS lab_path_cito_notice (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    method varchar(32) NOT NULL,
    minutes_from_receipt integer NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    notified_by_id uuid,
    notified_person varchar(256) NOT NULL,
    order_id uuid NOT NULL,
    read_back boolean NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    text text NOT NULL,
    CONSTRAINT pk_lab_path_cito_notice PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_path_cito_notice_tenant_id_order_id ON lab_path_cito_notice (tenant_id, order_id);

-- [ЛІС] lab_path_cyto_item (LabPathCytoItem)
CREATE TABLE IF NOT EXISTS lab_path_cyto_item (
    id uuid NOT NULL,
    code varchar(32) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    is_high boolean NOT NULL,
    is_normal boolean NOT NULL,
    kind varchar(16) NOT NULL,
    materials varchar(256),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    sort_order integer NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_path_cyto_item PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_path_cyto_item_tenant_id_kind_code ON lab_path_cyto_item (tenant_id, kind, code);

-- [ЛІС] lab_path_device (LabPathDevice)
CREATE TABLE IF NOT EXISTS lab_path_device (
    id uuid NOT NULL,
    code varchar(32) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    kind varchar(16) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(128) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_path_device PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_path_device_tenant_id_code ON lab_path_device (tenant_id, code);

-- [ЛІС] lab_path_dispatch (LabPathDispatch)
CREATE TABLE IF NOT EXISTS lab_path_dispatch (
    id uuid NOT NULL,
    address varchar(256) NOT NULL,
    channel varchar(16) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    error varchar(512),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_id uuid NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    report_id uuid NOT NULL,
    requested_by_id uuid,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_path_dispatch PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_path_dispatch_tenant_id ON lab_path_dispatch (tenant_id);

-- [ЛІС] lab_path_ihc_result (LabPathIhcResult)
CREATE TABLE IF NOT EXISTS lab_path_ihc_result (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    marker varchar(32) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    report_id uuid NOT NULL,
    result_text varchar(256),
    score varchar(32),
    slide_id uuid,
    tenant_id uuid NOT NULL,
    unit varchar(16),
    CONSTRAINT pk_lab_path_ihc_result PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_path_ihc_result_report_id ON lab_path_ihc_result (report_id);
CREATE INDEX IF NOT EXISTS ix_lab_path_ihc_result_tenant_id_report_id ON lab_path_ihc_result (tenant_id, report_id);

-- [ЛІС] lab_path_issue (LabPathIssue)
CREATE TABLE IF NOT EXISTS lab_path_issue (
    id uuid NOT NULL,
    block_id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    document varchar(128),
    due_back timestamp without time zone,
    issued_at timestamp without time zone NOT NULL,
    issued_by_id uuid,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_id uuid NOT NULL,
    purpose varchar(128) NOT NULL,
    recipient varchar(256) NOT NULL,
    recipient_unit varchar(256),
    record_state integer NOT NULL DEFAULT 2,
    returned_at timestamp without time zone,
    scope varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_path_issue PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_path_issue_tenant_id_block_id_returned_at ON lab_path_issue (tenant_id, block_id, returned_at);

-- [ЛІС] lab_path_material_type (LabPathMaterialType)
CREATE TABLE IF NOT EXISTS lab_path_material_type (
    id uuid NOT NULL,
    base_price numeric(18,2) NOT NULL,
    code varchar(16) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(128) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    service_group varchar(32),
    sla_days integer NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_path_material_type PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_path_material_type_tenant_id_code ON lab_path_material_type (tenant_id, code);

-- [ЛІС] lab_path_object (LabPathObject)
CREATE TABLE IF NOT EXISTS lab_path_object (
    id uuid NOT NULL,
    accepted boolean NOT NULL,
    barcode varchar(32) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    description varchar(512),
    display_order integer NOT NULL,
    fixation_start_at timestamp without time zone,
    fixative varchar(64),
    fragments integer NOT NULL,
    is_external boolean NOT NULL,
    is_labeled boolean NOT NULL,
    letter varchar(4) NOT NULL,
    localization varchar(256),
    mark varchar(32) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_id uuid NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    reject_reason varchar(256),
    remainder_note varchar(256),
    remainder_state varchar(16) NOT NULL,
    taken_at timestamp without time zone,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_path_object PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_path_object_tenant_id_barcode ON lab_path_object (tenant_id, barcode);
CREATE INDEX IF NOT EXISTS ix_lab_path_object_tenant_id_order_id ON lab_path_object (tenant_id, order_id);

-- [ЛІС] lab_path_price (LabPathPrice)
CREATE TABLE IF NOT EXISTS lab_path_price (
    id uuid NOT NULL,
    amount numeric(18,2) NOT NULL,
    code varchar(32) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(128) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_path_price PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_path_price_tenant_id_code ON lab_path_price (tenant_id, code);

-- [ЛІС] lab_path_referral (LabPathReferral)
CREATE TABLE IF NOT EXISTS lab_path_referral (
    id uuid NOT NULL,
    accepted_at timestamp without time zone,
    accepted_by_id uuid,
    assistant_id uuid,
    assistant_name varchar(256),
    biopsy_kind varchar(16) NOT NULL,
    cito_discrepancy varchar(16),
    cito_discrepancy_note varchar(512),
    cito_notified_at timestamp without time zone,
    clinical_data text,
    clinical_dx_icd10 varchar(256),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    cycle_day integer,
    cyto_material varchar(16),
    double_sign_reason varchar(32),
    external_blocks integer NOT NULL,
    external_date timestamp without time zone,
    external_institution varchar(256),
    external_number varchar(64),
    external_slides integer NOT NULL,
    form014_json text,
    gross_by_id uuid,
    gross_finished_at timestamp without time zone,
    intake_status varchar(16) NOT NULL,
    last_menstrual_date timestamp without time zone,
    macro text,
    marking_text varchar(1024),
    medical_card_no varchar(64),
    menopause_state varchar(16),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    operation_text varchar(1024),
    order_id uuid NOT NULL,
    pathologist_id uuid,
    pathologist_name varchar(256),
    prepared_at timestamp without time zone,
    price numeric(18,2) NOT NULL,
    primary_case_no varchar(64),
    record_state integer NOT NULL DEFAULT 2,
    referring_department varchar(256),
    referring_doctor varchar(256),
    reject_comment varchar(1024),
    reject_reason varchar(256),
    result_email varchar(256),
    screen_assessment varchar(16),
    screen_note varchar(512),
    screened_at timestamp without time zone,
    screener_id uuid,
    screener_name varchar(256),
    stage varchar(16) NOT NULL,
    template_name varchar(128),
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_path_referral PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_path_referral_assistant_id ON lab_path_referral (assistant_id);
CREATE INDEX IF NOT EXISTS ix_lab_path_referral_order_id ON lab_path_referral (order_id);
CREATE INDEX IF NOT EXISTS ix_lab_path_referral_pathologist_id ON lab_path_referral (pathologist_id);
CREATE INDEX IF NOT EXISTS ix_lab_path_referral_tenant_id_assistant_id ON lab_path_referral (tenant_id, assistant_id);
CREATE INDEX IF NOT EXISTS ix_lab_path_referral_tenant_id_intake_status ON lab_path_referral (tenant_id, intake_status);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_path_referral_tenant_id_order_id ON lab_path_referral (tenant_id, order_id);
CREATE INDEX IF NOT EXISTS ix_lab_path_referral_tenant_id_pathologist_id ON lab_path_referral (tenant_id, pathologist_id);

-- [ЛІС] lab_path_reject_reason (LabPathRejectReason)
CREATE TABLE IF NOT EXISTS lab_path_reject_reason (
    id uuid NOT NULL,
    code varchar(32) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_path_reject_reason PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_path_reject_reason_tenant_id ON lab_path_reject_reason (tenant_id);

-- [ЛІС] lab_path_report (LabPathReport)
CREATE TABLE IF NOT EXISTS lab_path_report (
    id uuid NOT NULL,
    addendum_type varchar(16),
    adequacy varchar(16),
    changes_diagnosis boolean NOT NULL,
    conclusion_text text,
    consultant_name varchar(256),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    cyto_category varchar(16),
    first_signature_ref varchar(128),
    first_signed_at timestamp without time zone,
    first_signed_by varchar(64),
    first_signed_by_name varchar(256),
    grade varchar(8),
    icd10 varchar(16),
    icdo_morph varchar(16),
    icdo_topo varchar(16),
    is_preliminary_sent boolean NOT NULL,
    kind varchar(16) NOT NULL,
    ln_positive integer,
    ln_total integer,
    lvi boolean,
    macro text,
    margin varchar(64),
    micro text,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_id uuid NOT NULL,
    pn varchar(16),
    pni boolean,
    pt varchar(16),
    reason varchar(1024),
    recommendation varchar(1024),
    record_state integer NOT NULL DEFAULT 2,
    signature_ref varchar(128),
    signed_at timestamp without time zone,
    signed_by varchar(64),
    signed_by_name varchar(256),
    tenant_id uuid NOT NULL,
    version integer NOT NULL,
    CONSTRAINT pk_lab_path_report PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_path_report_tenant_id_order_id_version ON lab_path_report (tenant_id, order_id, version);

-- [ЛІС] lab_path_sendout (LabPathSendOut)
CREATE TABLE IF NOT EXISTS lab_path_sendout (
    id uuid NOT NULL,
    addendum_version integer,
    block_id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    due_at timestamp without time zone,
    external_number varchar(64),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    note varchar(512),
    order_id uuid NOT NULL,
    performer_id uuid NOT NULL,
    purpose varchar(256) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    result_text text,
    returned_at timestamp without time zone,
    sent_at timestamp without time zone NOT NULL,
    sent_by_id uuid,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_path_sendout PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_path_sendout_performer_id ON lab_path_sendout (performer_id);
CREATE INDEX IF NOT EXISTS ix_lab_path_sendout_tenant_id_order_id ON lab_path_sendout (tenant_id, order_id);
CREATE INDEX IF NOT EXISTS ix_lab_path_sendout_tenant_id_performer_id ON lab_path_sendout (tenant_id, performer_id);
CREATE INDEX IF NOT EXISTS ix_lab_path_sendout_tenant_id_block_id_status ON lab_path_sendout (tenant_id, block_id, status);

-- [ЛІС] lab_path_slide (LabPathSlide)
CREATE TABLE IF NOT EXISTS lab_path_slide (
    id uuid NOT NULL,
    antibody_lot varchar(64),
    barcode varchar(32) NOT NULL,
    block_id uuid NOT NULL,
    code varchar(24) NOT NULL,
    control_at timestamp without time zone,
    control_result varchar(8),
    covered_at timestamp without time zone,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    dispose_reason varchar(256),
    disposed_at timestamp without time zone,
    is_external boolean NOT NULL,
    is_ihc boolean NOT NULL,
    marker varchar(32),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_id uuid NOT NULL,
    ordered_from varchar(8),
    reagent_expiry timestamp without time zone,
    reagent_lot_id uuid,
    record_state integer NOT NULL DEFAULT 2,
    replaces_slide_id uuid,
    stain_method varchar(128) NOT NULL,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    wsi_attached_at timestamp without time zone,
    wsi_attached_by_id uuid,
    wsi_format varchar(16),
    wsi_image_id uuid,
    wsi_magnification integer,
    wsi_note varchar(256),
    wsi_scanned_at timestamp without time zone,
    wsi_scanner varchar(128),
    wsi_url varchar(512),
    CONSTRAINT pk_lab_path_slide PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_path_slide_block_id ON lab_path_slide (block_id);
CREATE INDEX IF NOT EXISTS ix_lab_path_slide_tenant_id_barcode ON lab_path_slide (tenant_id, barcode);
CREATE INDEX IF NOT EXISTS ix_lab_path_slide_tenant_id_block_id ON lab_path_slide (tenant_id, block_id);
CREATE INDEX IF NOT EXISTS ix_lab_path_slide_tenant_id_order_id ON lab_path_slide (tenant_id, order_id);

-- [ЛІС] lab_path_slide_annotation (LabPathSlideAnnotation)
CREATE TABLE IF NOT EXISTS lab_path_slide_annotation (
    id uuid NOT NULL,
    area_um2 double precision,
    author_id uuid,
    author_name varchar(256),
    color varchar(16),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    image_id uuid,
    kind varchar(16) NOT NULL,
    label varchar(512),
    length_um double precision,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_id uuid NOT NULL,
    points varchar(8000) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    slide_id uuid NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_path_slide_annotation PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_path_slide_annotation_tenant_id_order_id ON lab_path_slide_annotation (tenant_id, order_id);
CREATE INDEX IF NOT EXISTS ix_lab_path_slide_annotation_tenant_id_slide_id ON lab_path_slide_annotation (tenant_id, slide_id);

-- [ЛІС] lab_path_slide_image (LabPathSlideImage)
CREATE TABLE IF NOT EXISTS lab_path_slide_image (
    id uuid NOT NULL,
    attachment_id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    error_text varchar(512),
    file_name varchar(256) NOT NULL,
    height integer,
    levels integer,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    mpp_x double precision,
    mpp_y double precision,
    objective_power integer,
    order_id uuid NOT NULL,
    overlap integer NOT NULL,
    ready_at timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    sha256 varchar(64) NOT NULL,
    size_bytes bigint NOT NULL,
    slide_id uuid NOT NULL,
    source_on_disk boolean NOT NULL,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    tile_size integer NOT NULL,
    width integer,
    CONSTRAINT pk_lab_path_slide_image PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_path_slide_image_tenant_id_attachment_id ON lab_path_slide_image (tenant_id, attachment_id);
CREATE INDEX IF NOT EXISTS ix_lab_path_slide_image_tenant_id_slide_id ON lab_path_slide_image (tenant_id, slide_id);

-- [ЛІС] lab_path_stage_log (LabPathStageLog)
CREATE TABLE IF NOT EXISTS lab_path_stage_log (
    id uuid NOT NULL,
    block_id uuid,
    comment varchar(512),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    device varchar(128),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_id uuid NOT NULL,
    performed_at timestamp without time zone NOT NULL,
    performed_by varchar(64),
    performed_by_name varchar(256),
    record_state integer NOT NULL DEFAULT 2,
    slide_id uuid,
    stage varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_path_stage_log PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_path_stage_log_tenant_id_order_id_performed_at ON lab_path_stage_log (tenant_id, order_id, performed_at);

-- [ЛІС] lab_path_storage_room (LabPathStorageRoom)
CREATE TABLE IF NOT EXISTS lab_path_storage_room (
    id uuid NOT NULL,
    code varchar(32) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(128) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_path_storage_room PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_path_storage_room_tenant_id ON lab_path_storage_room (tenant_id);

-- [ЛІС] lab_path_template (LabPathTemplate)
CREATE TABLE IF NOT EXISTS lab_path_template (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    macro text,
    micro text,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(128) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_path_template PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_path_template_tenant_id ON lab_path_template (tenant_id);

-- [ЛІС] lab_patient_app_link (LabPatientAppLink)
CREATE TABLE IF NOT EXISTS lab_patient_app_link (
    id uuid NOT NULL,
    consent_at timestamp without time zone,
    consent_confirmed boolean NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    external_profile varchar(128) NOT NULL,
    integration_id uuid NOT NULL,
    matched_by varchar(24) NOT NULL DEFAULT 'INN_BIRTHDATE',
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    patient_id uuid NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    revoked_at timestamp without time zone,
    revoked_by_id uuid,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_patient_app_link PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_patient_app_link_tenant_id_patient_id ON lab_patient_app_link (tenant_id, patient_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_patient_app_link_tenant_id_integration_id_external_profile ON lab_patient_app_link (tenant_id, integration_id, external_profile);

-- [ЛІС] lab_patient_app_link_request (LabPatientAppLinkRequest)
CREATE TABLE IF NOT EXISTS lab_patient_app_link_request (
    id uuid NOT NULL,
    birth_date timestamp without time zone,
    candidate_patient_ids varchar(2000) NOT NULL DEFAULT '[]',
    consent_confirmed boolean NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    external_profile varchar(128) NOT NULL,
    inn_masked varchar(16),
    integration_id uuid NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    reason varchar(24) NOT NULL DEFAULT 'AMBIGUOUS',
    record_state integer NOT NULL DEFAULT 2,
    requested_patient_id uuid,
    resolution_note varchar(256),
    resolved_at timestamp without time zone,
    resolved_by_id uuid,
    resolved_patient_id uuid,
    status varchar(16) NOT NULL DEFAULT 'PENDING',
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_patient_app_link_request PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_patient_app_link_request_tenant_id_status ON lab_patient_app_link_request (tenant_id, status);

-- [ЛІС] lab_patient_consent (LabPatientConsent)
CREATE TABLE IF NOT EXISTS lab_patient_consent (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    granted_at timestamp without time zone,
    is_granted boolean NOT NULL,
    kind varchar(32) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    note varchar(512),
    patient_id uuid NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    recorded_by_id uuid,
    revoked_at timestamp without time zone,
    source varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_patient_consent PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_patient_consent_patient_id ON lab_patient_consent (patient_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_patient_consent_tenant_id_patient_id_kind ON lab_patient_consent (tenant_id, patient_id, kind);

-- [ЛІС] lab_patient_merge (LabPatientMerge)
CREATE TABLE IF NOT EXISTS lab_patient_merge (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    different_ipn_confirmed boolean NOT NULL,
    merged_at timestamp without time zone NOT NULL,
    merged_by_id uuid,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    moved_json text NOT NULL,
    reason varchar(512) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    source_caption varchar(300),
    source_patient_id uuid NOT NULL,
    target_caption varchar(300),
    target_patient_id uuid NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_patient_merge PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_patient_merge_source_patient_id ON lab_patient_merge (source_patient_id);
CREATE INDEX IF NOT EXISTS ix_lab_patient_merge_target_patient_id ON lab_patient_merge (target_patient_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_patient_merge_tenant_id_source_patient_id ON lab_patient_merge (tenant_id, source_patient_id);
CREATE INDEX IF NOT EXISTS ix_lab_patient_merge_tenant_id_target_patient_id ON lab_patient_merge (tenant_id, target_patient_id);

-- [ЛІС] lab_patient_messenger_link (LabPatientMessengerLink)
CREATE TABLE IF NOT EXISTS lab_patient_messenger_link (
    id uuid NOT NULL,
    channel varchar(16) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    external_id varchar(128) NOT NULL,
    linked_at timestamp without time zone NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    patient_id uuid NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    revoked_at timestamp without time zone,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_patient_messenger_link PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_patient_messenger_link_patient_id ON lab_patient_messenger_link (patient_id);
CREATE INDEX IF NOT EXISTS ix_lab_patient_messenger_link_tenant_id_channel_external_id ON lab_patient_messenger_link (tenant_id, channel, external_id);
CREATE INDEX IF NOT EXISTS ix_lab_patient_messenger_link_tenant_id_patient_id_channel ON lab_patient_messenger_link (tenant_id, patient_id, channel);

-- [ЛІС] lab_patient_notification (LabPatientNotification)
CREATE TABLE IF NOT EXISTS lab_patient_notification (
    id uuid NOT NULL,
    attempts integer NOT NULL,
    channel varchar(16) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    idempotency_key varchar(128),
    last_error varchar(1024),
    locked_by varchar(96),
    locked_until timestamp without time zone,
    message_text varchar(1000),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    next_attempt_at timestamp without time zone,
    order_id uuid,
    patient_id uuid NOT NULL,
    payload text NOT NULL,
    provider_message_id varchar(128),
    reason_code varchar(32),
    recipient_employee_id uuid,
    recipient_masked varchar(128),
    recipient_payer_id uuid,
    recipient_type varchar(16) NOT NULL DEFAULT 'PATIENT',
    record_state integer NOT NULL DEFAULT 2,
    sent_at timestamp without time zone,
    status varchar(16) NOT NULL,
    template_code varchar(32),
    tenant_id uuid NOT NULL,
    updated_at timestamp without time zone,
    CONSTRAINT pk_lab_patient_notification PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_patient_notification_recipient_employee_id ON lab_patient_notification (recipient_employee_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_patient_notification_tenant_id_idempotency_key ON lab_patient_notification (tenant_id, idempotency_key);
CREATE INDEX IF NOT EXISTS ix_lab_patient_notification_tenant_id_status_next_attempt_at ON lab_patient_notification (tenant_id, status, next_attempt_at);

-- [ЛІС] lab_payer (LabPayer)
CREATE TABLE IF NOT EXISTS lab_payer (
    id uuid NOT NULL,
    allow_confidential_portal boolean NOT NULL,
    annual_limit_amount numeric(18,2),
    clinic_type varchar(24),
    code varchar(32) NOT NULL,
    contact_person varchar(256),
    contract_date timestamp without time zone,
    contract_number varchar(64),
    contract_valid_to timestamp without time zone,
    coverage_pct numeric(18,2) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    credit_limit_amount numeric(18,2),
    credit_limit_mode varchar(16) NOT NULL DEFAULT 'WARN',
    edrpou varchar(16),
    email varchar(128),
    franchise_amount numeric(18,2) NOT NULL,
    is_active boolean NOT NULL,
    kind varchar(16) NOT NULL,
    medical_program_id uuid,
    medlink_contract_id uuid,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    organization_name varchar(256),
    phone varchar(64),
    price_list_id uuid,
    record_state integer NOT NULL DEFAULT 2,
    requires_authorization boolean NOT NULL,
    requires_policy boolean NOT NULL,
    tenant_id uuid NOT NULL,
    visit_limit_amount numeric(18,2),
    CONSTRAINT pk_lab_payer PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_payer_price_list_id ON lab_payer (price_list_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_payer_tenant_id_code ON lab_payer (tenant_id, code);

-- [ЛІС] lab_payment (LabPayment)
CREATE TABLE IF NOT EXISTS lab_payment (
    id uuid NOT NULL,
    amount numeric(18,2) NOT NULL,
    card_mask varchar(24),
    cash_received numeric(18,2),
    cashier_id uuid,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    export_batch_id uuid,
    method varchar(16) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    note varchar(512),
    order_id uuid NOT NULL,
    paid_at timestamp without time zone NOT NULL,
    receipt_number varchar(32) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    register_id uuid,
    shift_id uuid,
    tenant_id uuid NOT NULL,
    terminal_auth_code varchar(16),
    terminal_rrn varchar(32),
    CONSTRAINT pk_lab_payment PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_payment_order_id ON lab_payment (order_id);
CREATE INDEX IF NOT EXISTS ix_lab_payment_tenant_id ON lab_payment (tenant_id);

-- [ЛІС] lab_performer (LabPerformer)
CREATE TABLE IF NOT EXISTS lab_performer (
    id uuid NOT NULL,
    address varchar(512),
    code varchar(32) NOT NULL,
    contract_date timestamp without time zone,
    contract_number varchar(128),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    default_tat_hours integer NOT NULL,
    department_id uuid,
    edrpou varchar(16),
    email varchar(128),
    exchange_mode varchar(16) NOT NULL,
    is_active boolean NOT NULL,
    kind varchar(16) NOT NULL,
    license_number varchar(128),
    medlink_provider varchar(32),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    phone varchar(64),
    record_state integer NOT NULL DEFAULT 2,
    report_note varchar(512),
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_performer PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_performer_department_id ON lab_performer (department_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_performer_tenant_id_code ON lab_performer (tenant_id, code);

-- [ЛІС] lab_performer_evaluation (LabPerformerEvaluation)
CREATE TABLE IF NOT EXISTS lab_performer_evaluation (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    decision varchar(16) NOT NULL,
    evaluated_at timestamp without time zone NOT NULL,
    evaluated_by_id uuid,
    metrics_json text NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    next_review_at timestamp without time zone,
    note varchar(1024),
    performer_id uuid NOT NULL,
    price_score integer NOT NULL,
    quality_score integer NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    service_score integer NOT NULL,
    tat_score integer NOT NULL,
    tenant_id uuid NOT NULL,
    total_score numeric(18,2) NOT NULL,
    year integer NOT NULL,
    CONSTRAINT pk_lab_performer_evaluation PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_performer_evaluation_performer_id ON lab_performer_evaluation (performer_id);
CREATE INDEX IF NOT EXISTS ix_lab_performer_evaluation_tenant_id_performer_id ON lab_performer_evaluation (tenant_id, performer_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_performer_evaluation_tenant_id_performer_id_year ON lab_performer_evaluation (tenant_id, performer_id, year);

-- [ЛІС] lab_performer_invoice (LabPerformerInvoice)
CREATE TABLE IF NOT EXISTS lab_performer_invoice (
    id uuid NOT NULL,
    amount numeric(18,2) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    difference numeric(18,2) NOT NULL,
    expected_amount numeric(18,2) NOT NULL,
    invoice_date timestamp without time zone NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    note varchar(512),
    number varchar(64) NOT NULL,
    paid_amount numeric(18,2) NOT NULL,
    paid_at timestamp without time zone,
    payment_ref varchar(128),
    performer_id uuid NOT NULL,
    period_from timestamp without time zone,
    period_to timestamp without time zone,
    reconciled_at timestamp without time zone,
    reconciled_by_id uuid,
    record_state integer NOT NULL DEFAULT 2,
    resolve_reason varchar(512),
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_performer_invoice PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_performer_invoice_performer_id ON lab_performer_invoice (performer_id);
CREATE INDEX IF NOT EXISTS ix_lab_performer_invoice_tenant_id_performer_id ON lab_performer_invoice (tenant_id, performer_id);
CREATE INDEX IF NOT EXISTS ix_lab_performer_invoice_tenant_id_performer_id_number ON lab_performer_invoice (tenant_id, performer_id, number);

-- [ЛІС] lab_performer_invoice_line (LabPerformerInvoiceLine)
CREATE TABLE IF NOT EXISTS lab_performer_invoice_line (
    id uuid NOT NULL,
    amount numeric(18,2) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    description varchar(256),
    expected_amount numeric(18,2) NOT NULL,
    external_code varchar(64),
    external_order_number varchar(64),
    invoice_id uuid NOT NULL,
    match_status varchar(16) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    send_out_item_id uuid,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_performer_invoice_line PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_performer_invoice_line_invoice_id ON lab_performer_invoice_line (invoice_id);
CREATE INDEX IF NOT EXISTS ix_lab_performer_invoice_line_send_out_item_id ON lab_performer_invoice_line (send_out_item_id);
CREATE INDEX IF NOT EXISTS ix_lab_performer_invoice_line_tenant_id_invoice_id ON lab_performer_invoice_line (tenant_id, invoice_id);
CREATE INDEX IF NOT EXISTS ix_lab_performer_invoice_line_tenant_id_send_out_item_id ON lab_performer_invoice_line (tenant_id, send_out_item_id);

-- [ЛІС] lab_performer_test (LabPerformerTest)
CREATE TABLE IF NOT EXISTS lab_performer_test (
    id uuid NOT NULL,
    cost numeric(18,2),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    external_code varchar(64),
    external_name varchar(256),
    is_active boolean NOT NULL,
    is_default_route boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    performer_id uuid NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    specimen_requirements varchar(512),
    tat_hours integer,
    tenant_id uuid NOT NULL,
    test_id uuid NOT NULL,
    CONSTRAINT pk_lab_performer_test PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_performer_test_performer_id ON lab_performer_test (performer_id);
CREATE INDEX IF NOT EXISTS ix_lab_performer_test_test_id ON lab_performer_test (test_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_performer_test_tenant_id_performer_id_test_id ON lab_performer_test (tenant_id, performer_id, test_id);

-- [ЛІС] lab_plate_run (LabPlateRun)
CREATE TABLE IF NOT EXISTS lab_plate_run (
    id uuid NOT NULL,
    applied_at timestamp without time zone,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    cutoff double precision,
    file_name varchar(256),
    imported_at timestamp without time zone NOT NULL,
    imported_by_id uuid,
    invalid_reason varchar(1024),
    is_valid boolean NOT NULL,
    kind varchar(8) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    number varchar(32) NOT NULL,
    protocol_id uuid NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_plate_run PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_plate_run_tenant_id_number ON lab_plate_run (tenant_id, number);

-- [ЛІС] lab_plate_well (LabPlateWell)
CREATE TABLE IF NOT EXISTS lab_plate_well (
    id uuid NOT NULL,
    applied_at timestamp without time zone,
    barcode varchar(64),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    ic_value double precision,
    index_value double precision,
    interpretation varchar(16),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    note varchar(256),
    order_test_id uuid,
    quantity double precision,
    record_state integer NOT NULL DEFAULT 2,
    retest_required boolean NOT NULL,
    role varchar(8) NOT NULL,
    run_id uuid NOT NULL,
    target varchar(64),
    tenant_id uuid NOT NULL,
    value double precision,
    well varchar(4) NOT NULL,
    CONSTRAINT pk_lab_plate_well PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_plate_well_run_id ON lab_plate_well (run_id);
CREATE INDEX IF NOT EXISTS ix_lab_plate_well_tenant_id_run_id_well ON lab_plate_well (tenant_id, run_id, well);

-- [ЛІС] lab_portal_otp (LabPortalOtp)
CREATE TABLE IF NOT EXISTS lab_portal_otp (
    id uuid NOT NULL,
    attempts integer NOT NULL,
    channel varchar(16) NOT NULL,
    code_hash varchar(64) NOT NULL,
    consumed_at timestamp without time zone,
    contact_hash varchar(64) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    expires_at timestamp without time zone NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_portal_otp PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_portal_otp_tenant_id_contact_hash_created_on ON lab_portal_otp (tenant_id, contact_hash, created_on);

-- [ЛІС] lab_preauth (LabPreauth)
CREATE TABLE IF NOT EXISTS lab_preauth (
    id uuid NOT NULL,
    approved_amount numeric(18,2) NOT NULL,
    authorization_number varchar(64),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    decided_at timestamp without time zone,
    decided_by_id uuid,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    note varchar(512),
    number varchar(32) NOT NULL,
    order_id uuid,
    patient_id uuid NOT NULL,
    patient_insurance_id uuid,
    payer_id uuid NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    reject_reason varchar(512),
    requested_amount numeric(18,2) NOT NULL,
    requested_at timestamp without time zone NOT NULL,
    requested_by_id uuid,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    valid_to timestamp without time zone,
    CONSTRAINT pk_lab_preauth PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_preauth_patient_id ON lab_preauth (patient_id);
CREATE INDEX IF NOT EXISTS ix_lab_preauth_patient_insurance_id ON lab_preauth (patient_insurance_id);
CREATE INDEX IF NOT EXISTS ix_lab_preauth_payer_id ON lab_preauth (payer_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_preauth_tenant_id_number ON lab_preauth (tenant_id, number);
CREATE INDEX IF NOT EXISTS ix_lab_preauth_tenant_id_patient_id ON lab_preauth (tenant_id, patient_id);
CREATE INDEX IF NOT EXISTS ix_lab_preauth_tenant_id_patient_insurance_id ON lab_preauth (tenant_id, patient_insurance_id);
CREATE INDEX IF NOT EXISTS ix_lab_preauth_tenant_id_payer_id ON lab_preauth (tenant_id, payer_id);
CREATE INDEX IF NOT EXISTS ix_lab_preauth_tenant_id_payer_id_status ON lab_preauth (tenant_id, payer_id, status);

-- [ЛІС] lab_preauth_item (LabPreauthItem)
CREATE TABLE IF NOT EXISTS lab_preauth_item (
    id uuid NOT NULL,
    amount numeric(18,2) NOT NULL,
    code varchar(64) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_approved boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    preauth_id uuid NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    test_id uuid NOT NULL,
    CONSTRAINT pk_lab_preauth_item PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_preauth_item_preauth_id ON lab_preauth_item (preauth_id);
CREATE INDEX IF NOT EXISTS ix_lab_preauth_item_tenant_id_preauth_id ON lab_preauth_item (tenant_id, preauth_id);

-- [ЛІС] lab_price_list (LabPriceList)
CREATE TABLE IF NOT EXISTS lab_price_list (
    id uuid NOT NULL,
    code varchar(32) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    currency varchar(3) NOT NULL,
    is_active boolean NOT NULL,
    is_default boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    valid_from timestamp without time zone,
    valid_to timestamp without time zone,
    CONSTRAINT pk_lab_price_list PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_price_list_tenant_id_code ON lab_price_list (tenant_id, code);

-- [ЛІС] lab_price_list_item (LabPriceListItem)
CREATE TABLE IF NOT EXISTS lab_price_list_item (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    price numeric(18,2) NOT NULL,
    price_list_id uuid NOT NULL,
    profile_id uuid,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    test_id uuid,
    CONSTRAINT pk_lab_price_list_item PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_price_list_item_price_list_id ON lab_price_list_item (price_list_id);
CREATE INDEX IF NOT EXISTS ix_lab_price_list_item_tenant_id_price_list_id_profile_id_test_id ON lab_price_list_item (tenant_id, price_list_id, profile_id, test_id);

-- [ЛІС] lab_price_package (LabPricePackage)
CREATE TABLE IF NOT EXISTS lab_price_package (
    id uuid NOT NULL,
    code varchar(32) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    member_ids_json text NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    price numeric(18,2) NOT NULL,
    price_list_id uuid NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_price_package PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_price_package_price_list_id ON lab_price_package (price_list_id);
CREATE INDEX IF NOT EXISTS ix_lab_price_package_tenant_id ON lab_price_package (tenant_id);

-- [ЛІС] lab_purchase_request (LabPurchaseRequest)
CREATE TABLE IF NOT EXISTS lab_purchase_request (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    division_id uuid,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    note varchar(1024),
    number varchar(32) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    sent_at timestamp without time zone,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_purchase_request PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_purchase_request_tenant_id_number ON lab_purchase_request (tenant_id, number);

-- [ЛІС] lab_purchase_request_line (LabPurchaseRequestLine)
CREATE TABLE IF NOT EXISTS lab_purchase_request_line (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    item_id uuid NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    packages integer NOT NULL,
    qty numeric(18,2) NOT NULL,
    reason varchar(16) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    request_id uuid NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_purchase_request_line PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_purchase_request_line_request_id ON lab_purchase_request_line (request_id);
CREATE INDEX IF NOT EXISTS ix_lab_purchase_request_line_tenant_id ON lab_purchase_request_line (tenant_id);

-- [ЛІС] lab_qc_calibrator_uncertainty (LabQcCalibratorUncertainty)
CREATE TABLE IF NOT EXISTS lab_qc_calibrator_uncertainty (
    id uuid NOT NULL,
    analyzer_id uuid NOT NULL,
    calibrator_lot varchar(64) NOT NULL,
    calibrator_name varchar(256),
    certificate_ref varchar(256),
    coverage_k double precision NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    expanded_uncertainty_pct double precision NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    test_code varchar(64) NOT NULL,
    valid_from timestamp without time zone NOT NULL,
    CONSTRAINT pk_lab_qc_calibrator_uncertainty PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_qc_calibrator_uncertainty_tenant_id_analyzer_id_test_code_valid_from ON lab_qc_calibrator_uncertainty (tenant_id, analyzer_id, test_code, valid_from);

-- [ЛІС] lab_qc_event (LabQcEvent)
CREATE TABLE IF NOT EXISTS lab_qc_event (
    id uuid NOT NULL,
    analyzer_id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    description varchar(1024) NOT NULL,
    event_type varchar(32) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    occurred_at timestamp without time zone NOT NULL,
    performed_by_id uuid,
    performed_by_name varchar(256),
    record_state integer NOT NULL DEFAULT 2,
    source varchar(32) NOT NULL,
    source_ref varchar(160),
    tenant_id uuid NOT NULL,
    test_code varchar(64),
    CONSTRAINT pk_lab_qc_event PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_qc_event_tenant_id_analyzer_id_occurred_at ON lab_qc_event (tenant_id, analyzer_id, occurred_at);
CREATE INDEX IF NOT EXISTS ix_lab_qc_event_tenant_id_source_source_ref ON lab_qc_event (tenant_id, source, source_ref);

-- [ЛІС] lab_qc_material (LabQcMaterial)
CREATE TABLE IF NOT EXISTS lab_qc_material (
    id uuid NOT NULL,
    active_rules_json text,
    analyzer_id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    expiry_date timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    level varchar(16) NOT NULL,
    lot_number varchar(64) NOT NULL,
    manufacturer varchar(128),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    open_stability_days integer NOT NULL,
    opened_at timestamp without time zone,
    previous_material_id uuid,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_qc_material PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_qc_material_analyzer_id ON lab_qc_material (analyzer_id);
CREATE INDEX IF NOT EXISTS ix_lab_qc_material_tenant_id ON lab_qc_material (tenant_id);

-- [ЛІС] lab_qc_result (LabQcResult)
CREATE TABLE IF NOT EXISTS lab_qc_result (
    id uuid NOT NULL,
    analyzer_id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_rejection boolean NOT NULL,
    is_warning boolean NOT NULL,
    lockout_enforced boolean NOT NULL,
    lockout_id uuid,
    measured_value double precision NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    operator_id varchar(64),
    qc_material_id uuid NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    resolution_action varchar(512),
    resolved_at timestamp without time zone,
    resolved_by_id uuid,
    run_at timestamp without time zone NOT NULL,
    target_mean double precision NOT NULL,
    target_sd double precision NOT NULL,
    tenant_id uuid NOT NULL,
    test_code varchar(64) NOT NULL,
    violated_rules_json text NOT NULL,
    z_score double precision NOT NULL,
    CONSTRAINT pk_lab_qc_result PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_qc_result_qc_material_id ON lab_qc_result (qc_material_id);
CREATE INDEX IF NOT EXISTS ix_lab_qc_result_tenant_id_qc_material_id_test_code_run_at ON lab_qc_result (tenant_id, qc_material_id, test_code, run_at);

-- [ЛІС] lab_qc_risk (LabQcRisk)
CREATE TABLE IF NOT EXISTS lab_qc_risk (
    id uuid NOT NULL,
    analyzer_id uuid,
    consequences varchar(1024),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    measures varchar(2000),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    owner_id uuid,
    probability integer NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    review_date timestamp without time zone,
    risk varchar(1024) NOT NULL,
    severity integer NOT NULL,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    test_code varchar(64) NOT NULL,
    CONSTRAINT pk_lab_qc_risk PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_qc_risk_tenant_id_test_code_analyzer_id_status ON lab_qc_risk (tenant_id, test_code, analyzer_id, status);

-- [ЛІС] lab_qc_signature (LabQcSignature)
CREATE TABLE IF NOT EXISTS lab_qc_signature (
    id uuid NOT NULL,
    comment varchar(512),
    content_hash varchar(64) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    document_id uuid NOT NULL,
    document_type varchar(32) NOT NULL,
    employee_id uuid NOT NULL,
    full_name varchar(256) NOT NULL,
    lab_role varchar(32),
    meaning varchar(16) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    position varchar(256),
    record_state integer NOT NULL DEFAULT 2,
    signed_at timestamp without time zone NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_qc_signature PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_qc_signature_tenant_id_document_type_document_id ON lab_qc_signature (tenant_id, document_type, document_id);

-- [ЛІС] lab_qc_target (LabQcTarget)
CREATE TABLE IF NOT EXISTS lab_qc_target (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_provisional boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    qc_material_id uuid NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    target_mean double precision NOT NULL,
    target_sd double precision NOT NULL,
    tea_pct double precision,
    tenant_id uuid NOT NULL,
    test_code varchar(64) NOT NULL,
    unit varchar(64),
    CONSTRAINT pk_lab_qc_target PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_qc_target_qc_material_id ON lab_qc_target (qc_material_id);
CREATE INDEX IF NOT EXISTS ix_lab_qc_target_tenant_id ON lab_qc_target (tenant_id);

-- [ЛІС] lab_qc_tea (LabQcTea)
CREATE TABLE IF NOT EXISTS lab_qc_tea (
    id uuid NOT NULL,
    analyzer_id uuid,
    approved_at timestamp without time zone NOT NULL,
    approved_by_id uuid,
    approved_by_name varchar(256),
    comment varchar(1024),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    source varchar(32) NOT NULL,
    tea_abs double precision,
    tea_pct double precision NOT NULL,
    tenant_id uuid NOT NULL,
    test_code varchar(64) NOT NULL,
    unit varchar(64),
    valid_from timestamp without time zone NOT NULL,
    valid_to timestamp without time zone,
    CONSTRAINT pk_lab_qc_tea PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_qc_tea_tenant_id_test_code_analyzer_id_valid_to ON lab_qc_tea (tenant_id, test_code, analyzer_id, valid_to);

-- [ЛІС] lab_queue_room (LabQueueRoom)
CREATE TABLE IF NOT EXISTS lab_queue_room (
    id uuid NOT NULL,
    code varchar(16) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(128) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    service_codes varchar(256) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_queue_room PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_queue_room_tenant_id_code ON lab_queue_room (tenant_id, code);

-- [ЛІС] lab_queue_service (LabQueueService)
CREATE TABLE IF NOT EXISTS lab_queue_service (
    id uuid NOT NULL,
    code varchar(8) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    kind varchar(16) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(128) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    sla_minutes integer NOT NULL,
    sort_order integer NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_queue_service PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_queue_service_tenant_id_code ON lab_queue_service (tenant_id, code);

-- [ЛІС] lab_queue_ticket (LabQueueTicket)
CREATE TABLE IF NOT EXISTS lab_queue_ticket (
    id uuid NOT NULL,
    access_code varchar(32) NOT NULL,
    appointment_at timestamp without time zone,
    call_count integer NOT NULL,
    called_at timestamp without time zone,
    called_by_id uuid,
    check_in_code varchar(16),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    done_at timestamp without time zone,
    issued_at timestamp without time zone NOT NULL,
    issued_by_id uuid,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    no_show_at timestamp without time zone,
    note varchar(256),
    number varchar(16) NOT NULL,
    order_id uuid,
    patient_id uuid,
    priority varchar(16) NOT NULL,
    queue_day varchar(10) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    room_id uuid,
    room_name varchar(128),
    seq integer NOT NULL,
    service_code varchar(8) NOT NULL,
    service_id uuid NOT NULL,
    serving_at timestamp without time zone,
    source varchar(8) NOT NULL,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    waiting_since timestamp without time zone,
    CONSTRAINT pk_lab_queue_ticket PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_queue_ticket_access_code ON lab_queue_ticket (access_code);
CREATE INDEX IF NOT EXISTS ix_lab_queue_ticket_patient_id ON lab_queue_ticket (patient_id);
CREATE INDEX IF NOT EXISTS ix_lab_queue_ticket_tenant_id_patient_id ON lab_queue_ticket (tenant_id, patient_id);
CREATE INDEX IF NOT EXISTS ix_lab_queue_ticket_tenant_id_queue_day_status ON lab_queue_ticket (tenant_id, queue_day, status);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_queue_ticket_tenant_id_queue_day_service_code_seq ON lab_queue_ticket (tenant_id, queue_day, service_code, seq);

-- [ЛІС] lab_reagent_consumption (LabReagentConsumption)
CREATE TABLE IF NOT EXISTS lab_reagent_consumption (
    id uuid NOT NULL,
    actor_id varchar(64),
    analyzer_id uuid,
    at timestamp without time zone NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    kind varchar(16) NOT NULL,
    lot_id uuid NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_test_id uuid,
    record_state integer NOT NULL DEFAULT 2,
    result_id uuid,
    sample_id uuid,
    shortfall integer NOT NULL,
    tenant_id uuid NOT NULL,
    test_code varchar(64),
    units integer NOT NULL,
    warning varchar(512),
    CONSTRAINT pk_lab_reagent_consumption PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_reagent_consumption_lot_id ON lab_reagent_consumption (lot_id);
CREATE INDEX IF NOT EXISTS ix_lab_reagent_consumption_tenant_id ON lab_reagent_consumption (tenant_id);

-- [ЛІС] lab_reagent_item (LabReagentItem)
CREATE TABLE IF NOT EXISTS lab_reagent_item (
    id uuid NOT NULL,
    catalog_number varchar(64),
    code varchar(32) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    manufacturer varchar(128),
    minimum_tests integer NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    storage varchar(64),
    tenant_id uuid NOT NULL,
    test_code varchar(64),
    unit varchar(32),
    CONSTRAINT pk_lab_reagent_item PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_reagent_item_tenant_id_code ON lab_reagent_item (tenant_id, code);

-- [ЛІС] lab_reagent_lot (LabReagentLot)
CREATE TABLE IF NOT EXISTS lab_reagent_lot (
    id uuid NOT NULL,
    analyzer_id uuid,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    expiry_date timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    lot_number varchar(64) NOT NULL,
    manufacturer varchar(128),
    minimum_tests integer NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    onboard_stability_days integer,
    opened_at timestamp without time zone,
    reagent_item_id uuid,
    reagent_name varchar(256) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    test_code varchar(64),
    tests_initial integer NOT NULL,
    tests_remaining integer NOT NULL,
    units_per_test integer NOT NULL,
    CONSTRAINT pk_lab_reagent_lot PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_reagent_lot_analyzer_id ON lab_reagent_lot (analyzer_id);
CREATE INDEX IF NOT EXISTS ix_lab_reagent_lot_tenant_id ON lab_reagent_lot (tenant_id);

-- [ЛІС] lab_reference_layer (LabReferenceLayer)
CREATE TABLE IF NOT EXISTS lab_reference_layer (
    id uuid NOT NULL,
    age_from double precision NOT NULL,
    age_group_id integer,
    age_to double precision NOT NULL,
    age_unit varchar(8) NOT NULL,
    analyzer_code varchar(64),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    crit_high double precision,
    crit_low double precision,
    delta_check_max_pct double precision,
    dilution double precision,
    gender varchar(8) NOT NULL,
    icd10_code varchar(16),
    is_active boolean NOT NULL,
    is_age boolean NOT NULL,
    is_gender boolean NOT NULL,
    is_menstrual_phase boolean NOT NULL,
    is_pregnancy boolean NOT NULL,
    layer_type varchar(32) NOT NULL,
    menstrual_phase varchar(32),
    method_code varchar(64),
    method_name varchar(256),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    norm_high double precision,
    norm_low double precision,
    norm_name varchar(256) NOT NULL,
    norm_text text,
    pregnancy_week_from integer,
    pregnancy_week_to integer,
    priority_order integer NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    source varchar(256),
    tenant_id uuid NOT NULL,
    test_code varchar(64) NOT NULL,
    test_id uuid,
    unit varchar(64),
    unit_id integer,
    CONSTRAINT pk_lab_reference_layer PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_reference_layer_tenant_id_test_code_method_code_priority_order ON lab_reference_layer (tenant_id, test_code, method_code, priority_order);

-- [ЛІС] lab_reflex_rule (LabReflexRule)
CREATE TABLE IF NOT EXISTS lab_reflex_rule (
    id uuid NOT NULL,
    auto_approve boolean NOT NULL,
    condition_operator varchar(16) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    description varchar(512),
    is_active boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    reflex_test_code varchar(64) NOT NULL,
    requires_same_sample boolean NOT NULL,
    tenant_id uuid NOT NULL,
    threshold_value double precision,
    trigger_test_code varchar(64) NOT NULL,
    CONSTRAINT pk_lab_reflex_rule PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_reflex_rule_tenant_id ON lab_reflex_rule (tenant_id);

-- [ЛІС] lab_reg_entry (LabRegEntry)
CREATE TABLE IF NOT EXISTS lab_reg_entry (
    id uuid NOT NULL,
    active_number varchar(64),
    annul_reason varchar(512),
    annulled_at timestamp without time zone,
    annulled_by_id uuid,
    backdate_reason varchar(512),
    barcodes varchar(512),
    biomaterial varchar(512),
    correction_reason varchar(512),
    corrects_entry_id uuid,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    executor_name varchar(256),
    is_backdated boolean NOT NULL,
    journal_id uuid NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    note varchar(1024),
    number_changed boolean NOT NULL,
    number_source varchar(16) NOT NULL,
    order_id uuid,
    order_number varchar(64),
    origin varchar(512),
    patient_name varchar(256),
    period_key varchar(16) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    recorded_at timestamp without time zone,
    reg_number varchar(64) NOT NULL,
    registered_at timestamp without time zone NOT NULL,
    registered_by_id uuid,
    results_text varchar(2000),
    sequence_value bigint NOT NULL,
    source_kind varchar(16) NOT NULL,
    source_ref varchar(64),
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    tests_text varchar(2000),
    CONSTRAINT pk_lab_reg_entry PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_reg_entry_journal_id ON lab_reg_entry (journal_id);
CREATE INDEX IF NOT EXISTS ix_lab_reg_entry_tenant_id_order_id ON lab_reg_entry (tenant_id, order_id);
CREATE INDEX IF NOT EXISTS ix_lab_reg_entry_tenant_id_journal_id_registered_at ON lab_reg_entry (tenant_id, journal_id, registered_at);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_reg_entry_tenant_id_journal_id_period_key_active_number ON lab_reg_entry (tenant_id, journal_id, period_key, active_number);
CREATE INDEX IF NOT EXISTS ix_lab_reg_entry_tenant_id_journal_id_period_key_reg_number ON lab_reg_entry (tenant_id, journal_id, period_key, reg_number);
CREATE INDEX IF NOT EXISTS ix_lab_reg_entry_tenant_id_journal_id_period_key_sequence_value ON lab_reg_entry (tenant_id, journal_id, period_key, sequence_value);
CREATE INDEX IF NOT EXISTS ix_lab_reg_entry_tenant_id_journal_id_source_kind_source_ref ON lab_reg_entry (tenant_id, journal_id, source_kind, source_ref);

-- [ЛІС] lab_reg_journal (LabRegJournal)
CREATE TABLE IF NOT EXISTS lab_reg_journal (
    id uuid NOT NULL,
    allow_manual boolean NOT NULL,
    assign_on varchar(16) NOT NULL,
    backdate_max_hours integer NOT NULL,
    code varchar(32) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    form_basis varchar(128),
    is_active boolean NOT NULL,
    kind varchar(24) NOT NULL,
    lab_section_id uuid,
    manual_pattern varchar(128),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    number_mask varchar(64) NOT NULL,
    print_columns_json text,
    record_state integer NOT NULL DEFAULT 2,
    reset_period varchar(8) NOT NULL,
    reuse_freed varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_reg_journal PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_reg_journal_lab_section_id ON lab_reg_journal (lab_section_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_reg_journal_tenant_id_code ON lab_reg_journal (tenant_id, code);

-- [ЛІС] lab_reg_number_change (LabRegNumberChange)
CREATE TABLE IF NOT EXISTS lab_reg_number_change (
    id uuid NOT NULL,
    changed_at timestamp without time zone NOT NULL,
    changed_by_id uuid,
    changed_by_name varchar(256) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    entry_id uuid NOT NULL,
    journal_id uuid NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    new_number varchar(64) NOT NULL,
    new_period_key varchar(16) NOT NULL,
    old_number varchar(64) NOT NULL,
    old_period_key varchar(16) NOT NULL,
    reason_code varchar(32) NOT NULL,
    reason_text varchar(1024),
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_reg_number_change PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_reg_number_change_entry_id ON lab_reg_number_change (entry_id);
CREATE INDEX IF NOT EXISTS ix_lab_reg_number_change_tenant_id_journal_id_old_period_key_old_number ON lab_reg_number_change (tenant_id, journal_id, old_period_key, old_number);

-- [ЛІС] lab_rejection_reason (LabRejectionReason)
CREATE TABLE IF NOT EXISTS lab_rejection_reason (
    id integer NOT NULL,
    category varchar(32) NOT NULL,
    code varchar(64) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    requires_recollection boolean NOT NULL,
    sort_order integer NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_rejection_reason PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_rejection_reason_tenant_id_code ON lab_rejection_reason (tenant_id, code);

-- [ЛІС] lab_report_archive (LabReportArchive)
CREATE TABLE IF NOT EXISTS lab_report_archive (
    id uuid NOT NULL,
    amend_reason varchar(512),
    amends_version_no integer,
    content_hash varchar(64) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    duplicates_printed integer NOT NULL,
    html text NOT NULL,
    issued_by_id uuid,
    kind varchar(16) NOT NULL,
    language varchar(8) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_id uuid NOT NULL,
    pdf bytea,
    record_state integer NOT NULL DEFAULT 2,
    template_id uuid,
    template_version integer,
    tenant_id uuid NOT NULL,
    variant varchar(16) NOT NULL,
    version_no integer NOT NULL,
    CONSTRAINT pk_lab_report_archive PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_report_archive_order_id ON lab_report_archive (order_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_report_archive_tenant_id_order_id_version_no ON lab_report_archive (tenant_id, order_id, version_no);

-- [ЛІС] lab_report_conclusion (LabReportConclusion)
CREATE TABLE IF NOT EXISTS lab_report_conclusion (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    indicator_codes varchar(1024),
    interpreter_employee_id uuid,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_id uuid NOT NULL,
    performer_employee_id uuid,
    record_state integer NOT NULL DEFAULT 2,
    source varchar(16) NOT NULL,
    template_id uuid,
    tenant_id uuid NOT NULL,
    text varchar(4000),
    CONSTRAINT pk_lab_report_conclusion PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_report_conclusion_interpreter_employee_id ON lab_report_conclusion (interpreter_employee_id);
CREATE INDEX IF NOT EXISTS ix_lab_report_conclusion_order_id ON lab_report_conclusion (order_id);
CREATE INDEX IF NOT EXISTS ix_lab_report_conclusion_performer_employee_id ON lab_report_conclusion (performer_employee_id);
CREATE INDEX IF NOT EXISTS ix_lab_report_conclusion_tenant_id_interpreter_employee_id ON lab_report_conclusion (tenant_id, interpreter_employee_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_report_conclusion_tenant_id_order_id ON lab_report_conclusion (tenant_id, order_id);
CREATE INDEX IF NOT EXISTS ix_lab_report_conclusion_tenant_id_performer_employee_id ON lab_report_conclusion (tenant_id, performer_employee_id);

-- [ЛІС] lab_report_definition (LabReportDefinition)
CREATE TABLE IF NOT EXISTS lab_report_definition (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    dataset varchar(32) NOT NULL,
    definition_json text NOT NULL,
    description varchar(1024),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    owner_id uuid,
    record_state integer NOT NULL DEFAULT 2,
    roles varchar(512),
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_report_definition PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_report_definition_tenant_id ON lab_report_definition (tenant_id);

-- [ЛІС] lab_report_delivery (LabReportDelivery)
CREATE TABLE IF NOT EXISTS lab_report_delivery (
    id uuid NOT NULL,
    attempts integer NOT NULL,
    batch_id uuid,
    by_employee_id uuid,
    channel varchar(16) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    last_error varchar(1024),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    next_attempt_at timestamp without time zone,
    order_id uuid NOT NULL,
    recipient_masked varchar(128),
    record_state integer NOT NULL DEFAULT 2,
    sent_at timestamp without time zone,
    setting_id uuid,
    status varchar(16) NOT NULL,
    target_id uuid,
    target_type varchar(16),
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_report_delivery PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_report_delivery_tenant_id_order_id_channel ON lab_report_delivery (tenant_id, order_id, channel);
CREATE INDEX IF NOT EXISTS ix_lab_report_delivery_tenant_id_status_next_attempt_at ON lab_report_delivery (tenant_id, status, next_attempt_at);

-- [ЛІС] lab_report_delivery_setting (LabReportDeliverySetting)
CREATE TABLE IF NOT EXISTS lab_report_delivery_setting (
    id uuid NOT NULL,
    at_time varchar(8),
    channel varchar(16) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    email varchar(256),
    every_hours integer NOT NULL,
    format varchar(16) NOT NULL,
    is_active boolean NOT NULL,
    last_run_at timestamp without time zone,
    mode varchar(16) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    target_id uuid NOT NULL,
    target_type varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    webhook_url varchar(512),
    CONSTRAINT pk_lab_report_delivery_setting PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_report_delivery_setting_tenant_id_target_type_target_id ON lab_report_delivery_setting (tenant_id, target_type, target_id);

-- [ЛІС] lab_report_handover_act (LabReportHandoverAct)
CREATE TABLE IF NOT EXISTS lab_report_handover_act (
    id uuid NOT NULL,
    act_date timestamp without time zone NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    handed_by_id uuid,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    number varchar(32) NOT NULL,
    order_ids_json text NOT NULL,
    orders_count integer NOT NULL,
    payer_id uuid,
    pdf bytea,
    recipient_name varchar(256) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    sha256 varchar(64) NOT NULL,
    sheets integer NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_report_handover_act PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_report_handover_act_tenant_id_number ON lab_report_handover_act (tenant_id, number);

-- [ЛІС] lab_report_run (LabReportRun)
CREATE TABLE IF NOT EXISTS lab_report_run (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    format varchar(8) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    params_json text,
    patient_id uuid,
    record_state integer NOT NULL DEFAULT 2,
    report_type varchar(32) NOT NULL,
    rows integer NOT NULL,
    run_at timestamp without time zone NOT NULL,
    run_by varchar(64),
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_report_run PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_report_run_patient_id ON lab_report_run (patient_id);
CREATE INDEX IF NOT EXISTS ix_lab_report_run_tenant_id_run_at ON lab_report_run (tenant_id, run_at);

-- [ЛІС] lab_report_schedule (LabReportSchedule)
CREATE TABLE IF NOT EXISTS lab_report_schedule (
    id uuid NOT NULL,
    at_time varchar(8) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    day_of_month integer,
    day_of_week integer,
    emails varchar(1024),
    format varchar(8) NOT NULL,
    frequency varchar(16) NOT NULL,
    last_error varchar(1024),
    last_run_at timestamp without time zone,
    last_status varchar(16),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    next_run_at timestamp without time zone,
    owner_id uuid,
    params_json text NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    report_type varchar(96) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_report_schedule PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_report_schedule_tenant_id_next_run_at ON lab_report_schedule (tenant_id, next_run_at);

-- [ЛІС] lab_report_template (LabReportTemplate)
CREATE TABLE IF NOT EXISTS lab_report_template (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    footer_text text,
    header_note varchar(512),
    is_active boolean NOT NULL,
    languages varchar(32) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(128) NOT NULL,
    note varchar(512),
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    title varchar(256),
    variant varchar(16) NOT NULL,
    version integer NOT NULL,
    CONSTRAINT pk_lab_report_template PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_report_template_tenant_id_variant_version ON lab_report_template (tenant_id, variant, version);

-- [ЛІС] lab_reserve_barcode_range (LabReserveBarcodeRange)
CREATE TABLE IF NOT EXISTS lab_reserve_barcode_range (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    digits integer NOT NULL,
    division_id uuid NOT NULL,
    issued_at timestamp without time zone NOT NULL,
    issued_by_id uuid,
    issued_to varchar(256),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    note varchar(512),
    prefix varchar(16) NOT NULL,
    range_from bigint NOT NULL,
    range_to bigint NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_reserve_barcode_range PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_reserve_barcode_range_division_id ON lab_reserve_barcode_range (division_id);
CREATE INDEX IF NOT EXISTS ix_lab_reserve_barcode_range_tenant_id_prefix_range_from ON lab_reserve_barcode_range (tenant_id, prefix, range_from);

-- [ЛІС] lab_resource_rate (LabResourceRate)
CREATE TABLE IF NOT EXISTS lab_resource_rate (
    id uuid NOT NULL,
    code varchar(64) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    hourly_rate numeric(18,2) NOT NULL,
    is_active boolean NOT NULL,
    kind varchar(16) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    note varchar(512),
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_resource_rate PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_resource_rate_tenant_id_kind_code ON lab_resource_rate (tenant_id, kind, code);

-- [ЛІС] lab_result_access_log (LabResultAccessLog)
CREATE TABLE IF NOT EXISTS lab_result_access_log (
    id uuid NOT NULL,
    action varchar(16) NOT NULL,
    anonymous_code varchar(32),
    at timestamp without time zone NOT NULL,
    channel varchar(32) NOT NULL,
    comment varchar(512),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    employee_id uuid,
    employee_name varchar(256),
    ip varchar(64),
    is_confidential boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_id uuid,
    order_number varchar(32),
    patient_id uuid,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    test_codes varchar(1024),
    CONSTRAINT pk_lab_result_access_log PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_result_access_log_tenant_id_at ON lab_result_access_log (tenant_id, at);
CREATE INDEX IF NOT EXISTS ix_lab_result_access_log_tenant_id_order_id_at ON lab_result_access_log (tenant_id, order_id, at);
CREATE INDEX IF NOT EXISTS ix_lab_result_access_log_tenant_id_patient_id_at ON lab_result_access_log (tenant_id, patient_id, at);

-- [ЛІС] lab_result_attachment (LabResultAttachment)
CREATE TABLE IF NOT EXISTS lab_result_attachment (
    id uuid NOT NULL,
    analyzer_id uuid,
    channel varchar(64) NOT NULL,
    content_type varchar(64),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    data bytea,
    kind varchar(16) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_id uuid,
    order_test_id uuid,
    received_at timestamp without time zone NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    sample_id uuid,
    series_json text,
    show_on_report boolean NOT NULL,
    source varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    title varchar(256),
    CONSTRAINT pk_lab_result_attachment PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_result_attachment_tenant_id_order_test_id ON lab_result_attachment (tenant_id, order_test_id);
CREATE INDEX IF NOT EXISTS ix_lab_result_attachment_tenant_id_order_id_sample_id ON lab_result_attachment (tenant_id, order_id, sample_id);

-- [ЛІС] lab_result_attempt (LabResultAttempt)
CREATE TABLE IF NOT EXISTS lab_result_attempt (
    id uuid NOT NULL,
    accepted_at timestamp without time zone,
    accepted_by_id uuid,
    analyzer_flags varchar(64),
    analyzer_id uuid,
    attempt_no integer NOT NULL,
    comment varchar(1024),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    dilution_factor double precision,
    entered_at timestamp without time zone NOT NULL,
    entered_by_id uuid,
    flag varchar(16) NOT NULL,
    is_accepted boolean NOT NULL,
    kind varchar(16) NOT NULL,
    measured_at timestamp without time zone,
    method_code varchar(64),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    numeric_value double precision,
    order_test_id uuid NOT NULL,
    out_of_linearity boolean NOT NULL,
    raw_message_id uuid,
    raw_value double precision,
    reagent_lot_id uuid,
    reason_code varchar(32),
    reason_text varchar(1024),
    record_state integer NOT NULL DEFAULT 2,
    report_text text,
    string_value varchar(512),
    superseded_by_rerun boolean NOT NULL,
    tenant_id uuid NOT NULL,
    unit varchar(64),
    CONSTRAINT pk_lab_result_attempt PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_result_attempt_order_test_id ON lab_result_attempt (order_test_id);
CREATE INDEX IF NOT EXISTS ix_lab_result_attempt_tenant_id_raw_message_id ON lab_result_attempt (tenant_id, raw_message_id);

-- [ЛІС] lab_result_dictionary_item (LabResultDictionaryItem)
CREATE TABLE IF NOT EXISTS lab_result_dictionary_item (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_abnormal boolean NOT NULL,
    is_active boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    short_code varchar(16) NOT NULL,
    sort_order integer NOT NULL,
    tenant_id uuid NOT NULL,
    test_code varchar(64) NOT NULL,
    value varchar(256) NOT NULL,
    CONSTRAINT pk_lab_result_dictionary_item PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_result_dictionary_item_tenant_id_test_code_short_code ON lab_result_dictionary_item (tenant_id, test_code, short_code);

-- [ЛІС] lab_result_history (LabResultHistory)
CREATE TABLE IF NOT EXISTS lab_result_history (
    id uuid NOT NULL,
    action varchar(32) NOT NULL,
    actor_id varchar(64),
    at timestamp without time zone NOT NULL,
    comment varchar(1024),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    flag varchar(16),
    measured_at timestamp without time zone,
    method_code varchar(64),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    numeric_value double precision,
    order_test_id uuid NOT NULL,
    raw_message_id uuid,
    reason_code varchar(32),
    reason_text varchar(1024),
    record_state integer NOT NULL DEFAULT 2,
    report_text text,
    result_id uuid NOT NULL,
    snapshot_json text,
    source varchar(16),
    string_value varchar(512),
    tenant_id uuid NOT NULL,
    verification_mode varchar(24),
    version integer NOT NULL,
    CONSTRAINT pk_lab_result_history PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_result_history_tenant_id_raw_message_id ON lab_result_history (tenant_id, raw_message_id);

-- [ЛІС] lab_result_interpretation (LabResultInterpretation)
CREATE TABLE IF NOT EXISTS lab_result_interpretation (
    id uuid NOT NULL,
    author_id uuid,
    authored_at timestamp without time zone NOT NULL,
    changed_after_release boolean NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_current boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_id uuid NOT NULL,
    order_test_id uuid,
    record_state integer NOT NULL DEFAULT 2,
    template_id uuid,
    tenant_id uuid NOT NULL,
    text varchar(4000) NOT NULL,
    version integer NOT NULL,
    CONSTRAINT pk_lab_result_interpretation PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_result_interpretation_tenant_id_order_id_order_test_id ON lab_result_interpretation (tenant_id, order_id, order_test_id);

-- [ЛІС] lab_route_deviation (LabRouteDeviation)
CREATE TABLE IF NOT EXISTS lab_route_deviation (
    id uuid NOT NULL,
    analyzer_id uuid,
    barcode varchar(32),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    detected_at timestamp without time zone NOT NULL,
    escalated_at timestamp without time zone,
    escalated_to_role varchar(64),
    escalation_level integer NOT NULL,
    executor_id uuid,
    kind varchar(16) NOT NULL,
    minutes_over integer NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_id uuid,
    reason varchar(512),
    record_state integer NOT NULL DEFAULT 2,
    resolution_note varchar(512),
    resolved_at timestamp without time zone,
    resolved_by_id uuid,
    route_id uuid NOT NULL,
    sample_id uuid NOT NULL,
    stage_code varchar(32) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_route_deviation PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_route_deviation_tenant_id_resolved_at_detected_at ON lab_route_deviation (tenant_id, resolved_at, detected_at);
CREATE INDEX IF NOT EXISTS ix_lab_route_deviation_tenant_id_sample_id_stage_code_kind ON lab_route_deviation (tenant_id, sample_id, stage_code, kind);

-- [ЛІС] lab_route_map (LabRouteMap)
CREATE TABLE IF NOT EXISTS lab_route_map (
    id uuid NOT NULL,
    code varchar(32) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    escalation_minutes integer NOT NULL,
    is_active boolean NOT NULL,
    is_default boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    note varchar(1024),
    record_state integer NOT NULL DEFAULT 2,
    section_code varchar(64),
    tenant_id uuid NOT NULL,
    test_code varchar(64),
    CONSTRAINT pk_lab_route_map PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_route_map_tenant_id_code ON lab_route_map (tenant_id, code);

-- [ЛІС] lab_route_step (LabRouteStep)
CREATE TABLE IF NOT EXISTS lab_route_step (
    id uuid NOT NULL,
    alt_analyzer_ids varchar(512),
    analyzer_id uuid,
    checklist_json text NOT NULL,
    competency_code varchar(64),
    competency_kind varchar(16),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    division_id uuid,
    is_required boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    norm_minutes integer NOT NULL,
    norm_wait_minutes integer NOT NULL,
    reactions_json text NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    role_code varchar(64),
    route_id uuid NOT NULL,
    seq integer NOT NULL,
    stage_code varchar(32) NOT NULL,
    tenant_id uuid NOT NULL,
    tolerance_minutes integer NOT NULL,
    CONSTRAINT pk_lab_route_step PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_route_step_tenant_id_route_id_seq ON lab_route_step (tenant_id, route_id, seq);

-- [ЛІС] lab_routing_log (LabRoutingLog)
CREATE TABLE IF NOT EXISTS lab_routing_log (
    id uuid NOT NULL,
    actor_id varchar(64),
    analyzer_id uuid,
    at timestamp without time zone NOT NULL,
    candidates_json text,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    event varchar(16) NOT NULL,
    from_analyzer_id uuid,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_id uuid,
    order_test_id uuid NOT NULL,
    reason varchar(512),
    record_state integer NOT NULL DEFAULT 2,
    routed_by varchar(16) NOT NULL,
    rule varchar(64),
    tenant_id uuid NOT NULL,
    test_code varchar(64),
    CONSTRAINT pk_lab_routing_log PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_routing_log_tenant_id_at ON lab_routing_log (tenant_id, at);
CREATE INDEX IF NOT EXISTS ix_lab_routing_log_tenant_id_order_test_id ON lab_routing_log (tenant_id, order_test_id);

-- [ЛІС] lab_sample_disposal_act (LabSampleDisposalAct)
CREATE TABLE IF NOT EXISTS lab_sample_disposal_act (
    id uuid NOT NULL,
    act_date timestamp without time zone NOT NULL,
    commission_json text,
    composed_by_id uuid,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    items_count integer NOT NULL,
    items_json text NOT NULL,
    method varchar(256),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    note varchar(512),
    number varchar(32) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    signed_at timestamp without time zone,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_sample_disposal_act PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_sample_disposal_act_tenant_id_number ON lab_sample_disposal_act (tenant_id, number);

-- [ЛІС] lab_sample_logistics (LabSampleLogistics)
CREATE TABLE IF NOT EXISTS lab_sample_logistics (
    id uuid NOT NULL,
    courier_name varchar(128),
    courier_phone varchar(32),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    destination_department_id uuid NOT NULL,
    dispatched_at timestamp without time zone,
    dispatched_by_id uuid,
    is_cold_chain_violated boolean NOT NULL,
    manifest_number varchar(64) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    notes text,
    origin_department_id uuid NOT NULL,
    received_at timestamp without time zone,
    received_by_id uuid,
    record_state integer NOT NULL DEFAULT 2,
    route_id uuid,
    status varchar(16) NOT NULL,
    temperature_dispatch double precision,
    temperature_receipt double precision,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_sample_logistics PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_sample_logistics_destination_department_id ON lab_sample_logistics (destination_department_id);
CREATE INDEX IF NOT EXISTS ix_lab_sample_logistics_origin_department_id ON lab_sample_logistics (origin_department_id);
CREATE INDEX IF NOT EXISTS ix_lab_sample_logistics_tenant_id ON lab_sample_logistics (tenant_id);

-- [ЛІС] lab_sample_logistics_item (LabSampleLogisticsItem)
CREATE TABLE IF NOT EXISTS lab_sample_logistics_item (
    id uuid NOT NULL,
    barcode varchar(32) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    logistics_id uuid NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    sample_id uuid NOT NULL,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_sample_logistics_item PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_sample_logistics_item_logistics_id ON lab_sample_logistics_item (logistics_id);
CREATE INDEX IF NOT EXISTS ix_lab_sample_logistics_item_sample_id ON lab_sample_logistics_item (sample_id);
CREATE INDEX IF NOT EXISTS ix_lab_sample_logistics_item_tenant_id ON lab_sample_logistics_item (tenant_id);

-- [ЛІС] lab_sample_retention_policy (LabSampleRetentionPolicy)
CREATE TABLE IF NOT EXISTS lab_sample_retention_policy (
    id uuid NOT NULL,
    biomaterial_type_id integer,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    note varchar(512),
    record_state integer NOT NULL DEFAULT 2,
    retention_days integer NOT NULL,
    section_id uuid,
    storage_temperature varchar(64),
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_sample_retention_policy PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_sample_retention_policy_tenant_id_section_id_biomaterial_type_id ON lab_sample_retention_policy (tenant_id, section_id, biomaterial_type_id);

-- [ЛІС] lab_sample_stage_event (LabSampleStageEvent)
CREATE TABLE IF NOT EXISTS lab_sample_stage_event (
    id uuid NOT NULL,
    at timestamp without time zone NOT NULL,
    by_id varchar(64),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    data_json text,
    instrument_id varchar(64),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    note varchar(1024),
    record_state integer NOT NULL DEFAULT 2,
    sample_id uuid NOT NULL,
    stage_code varchar(32) NOT NULL,
    temperature double precision,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_sample_stage_event PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_sample_stage_event_sample_id ON lab_sample_stage_event (sample_id);
CREATE INDEX IF NOT EXISTS ix_lab_sample_stage_event_tenant_id_sample_id_at ON lab_sample_stage_event (tenant_id, sample_id, at);

-- [ЛІС] lab_section (LabSection)
CREATE TABLE IF NOT EXISTS lab_section (
    id uuid NOT NULL,
    auto_release_verified boolean NOT NULL,
    code varchar(32) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    department_id uuid,
    is_active boolean NOT NULL,
    journal_mask varchar(64) NOT NULL,
    journal_reset_period varchar(8) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    secondary_mask varchar(64),
    section_type varchar(32) NOT NULL,
    tenant_id uuid NOT NULL,
    workflow_template_code varchar(32) NOT NULL,
    CONSTRAINT pk_lab_section PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_section_department_id ON lab_section (department_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_section_tenant_id_code ON lab_section (tenant_id, code);

-- [ЛІС] lab_section_journal_entry (LabSectionJournalEntry)
CREATE TABLE IF NOT EXISTS lab_section_journal_entry (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    day_number integer NOT NULL,
    journal_number varchar(64) NOT NULL,
    lab_section_id uuid NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_id uuid NOT NULL,
    order_test_ids_json text NOT NULL,
    period_key varchar(16) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    reg_entry_id uuid,
    registered_at timestamp without time zone NOT NULL,
    registered_by_id uuid,
    sample_id uuid,
    secondary_number varchar(64),
    sequence_value bigint NOT NULL,
    status varchar(16) NOT NULL,
    status_reason varchar(512),
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_section_journal_entry PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_section_journal_entry_lab_section_id ON lab_section_journal_entry (lab_section_id);
CREATE INDEX IF NOT EXISTS ix_lab_section_journal_entry_order_id ON lab_section_journal_entry (order_id);
CREATE INDEX IF NOT EXISTS ix_lab_section_journal_entry_sample_id ON lab_section_journal_entry (sample_id);
CREATE INDEX IF NOT EXISTS ix_lab_section_journal_entry_tenant_id_lab_section_id_registered_at ON lab_section_journal_entry (tenant_id, lab_section_id, registered_at);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_section_journal_entry_tenant_id_order_id_lab_section_id_sample_id ON lab_section_journal_entry (tenant_id, order_id, lab_section_id, sample_id);

-- [ЛІС] lab_seed_marker (LabSeedMarker)
CREATE TABLE IF NOT EXISTS lab_seed_marker (
    tenant_id uuid NOT NULL,
    code uuid NOT NULL,
    applied_on timestamp without time zone NOT NULL,
    note varchar(256),
    CONSTRAINT pk_lab_seed_marker PRIMARY KEY (tenant_id, code)
);
CREATE INDEX IF NOT EXISTS ix_lab_seed_marker_tenant_id ON lab_seed_marker (tenant_id);

-- [ЛІС] lab_send_out (LabSendOut)
CREATE TABLE IF NOT EXISTS lab_send_out (
    id uuid NOT NULL,
    accepted_at timestamp without time zone,
    completed_at timestamp without time zone,
    courier_name varchar(128),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    dispatched_at timestamp without time zone,
    dispatched_by_id uuid,
    external_batch_number varchar(64),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    notes text,
    number varchar(32) NOT NULL,
    performer_id uuid NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    status varchar(16) NOT NULL,
    temperature_dispatch double precision,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_send_out PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_send_out_performer_id ON lab_send_out (performer_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_send_out_tenant_id_number ON lab_send_out (tenant_id, number);

-- [ЛІС] lab_send_out_item (LabSendOutItem)
CREATE TABLE IF NOT EXISTS lab_send_out_item (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    due_at timestamp without time zone,
    external_code varchar(64),
    external_order_number varchar(64),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_test_id uuid NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    reject_reason varchar(512),
    result_received_at timestamp without time zone,
    sample_id uuid,
    send_out_id uuid NOT NULL,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_send_out_item PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_send_out_item_order_test_id ON lab_send_out_item (order_test_id);
CREATE INDEX IF NOT EXISTS ix_lab_send_out_item_sample_id ON lab_send_out_item (sample_id);
CREATE INDEX IF NOT EXISTS ix_lab_send_out_item_send_out_id ON lab_send_out_item (send_out_id);
CREATE INDEX IF NOT EXISTS ix_lab_send_out_item_tenant_id ON lab_send_out_item (tenant_id);

-- [ЛІС] lab_service_package (LabServicePackage)
CREATE TABLE IF NOT EXISTS lab_service_package (
    id uuid NOT NULL,
    code varchar(64) NOT NULL,
    context varchar(16) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    is_cito boolean NOT NULL,
    items_json text NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    purpose varchar(256),
    record_state integer NOT NULL DEFAULT 2,
    source_version varchar(32),
    synced_on timestamp without time zone,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_service_package PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_service_package_tenant_id_code ON lab_service_package (tenant_id, code);

-- [ЛІС] lab_service_resource (LabServiceResource)
CREATE TABLE IF NOT EXISTS lab_service_resource (
    id uuid NOT NULL,
    analyzer_id uuid,
    competency_code varchar(64),
    competency_kind varchar(16),
    conditions varchar(512),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    kind varchar(16) NOT NULL,
    minutes numeric(18,2) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    note varchar(512),
    positions_per_series integer NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    resource_code varchar(64) NOT NULL,
    stage varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    test_code varchar(64) NOT NULL,
    CONSTRAINT pk_lab_service_resource PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_service_resource_tenant_id_test_code_kind ON lab_service_resource (tenant_id, test_code, kind);

-- [ЛІС] lab_settings (LabSettings)
CREATE TABLE IF NOT EXISTS lab_settings (
    id uuid NOT NULL,
    accept_long_barcodes boolean NOT NULL,
    auto_reroute_offline boolean NOT NULL,
    autoverify_mode varchar(16) NOT NULL,
    autoverify_suspend_reason varchar(512),
    autoverify_suspended boolean NOT NULL,
    autoverify_suspended_at timestamp without time zone,
    autoverify_suspended_by varchar(64),
    barcode_prefix varchar(16),
    block_on_expired_calibration boolean NOT NULL,
    blood_group_journal_only_verified boolean NOT NULL,
    blood_group_test_codes varchar(256) NOT NULL DEFAULT 'BLOOD_ABO',
    calibration_warn_days integer NOT NULL,
    clinic_profile varchar(32),
    cold_chain_max_c double precision NOT NULL,
    cold_chain_min_c double precision NOT NULL,
    competency_check_mode varchar(16) NOT NULL DEFAULT 'OFF',
    competency_check_point varchar(16) NOT NULL DEFAULT 'VERIFY',
    conclusion_templates_enabled boolean NOT NULL,
    confidential_patient_notice varchar(16) NOT NULL DEFAULT 'NONE',
    courier_max_transit_minutes integer NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    critical_escalation_employee_id uuid,
    critical_escalation_minutes integer NOT NULL,
    critical_methods varchar(128) NOT NULL,
    critical_notify_enabled boolean NOT NULL,
    critical_notify_mode varchar(16) NOT NULL,
    critical_phone_required boolean NOT NULL,
    critical_readback_required boolean NOT NULL,
    critical_require_doctor_comment boolean NOT NULL,
    director_name varchar(256),
    distribution_target_minutes integer NOT NULL,
    duplicate_order_window_hours integer NOT NULL,
    ehealth_session_idle_minutes integer NOT NULL,
    ehealth_session_ttl_minutes integer NOT NULL,
    ehealth_submit_inpatient boolean NOT NULL,
    identification_scheme varchar(24) NOT NULL DEFAULT 'TUBE_UNIQUE',
    intervention_categories varchar(256) NOT NULL DEFAULT 'laboratory_procedure',
    intervention_sync_cron varchar(64) NOT NULL DEFAULT '0 3 * * *',
    label_printer_host varchar(128),
    label_printer_name varchar(128),
    label_printer_port integer NOT NULL,
    lock_closed_orders boolean NOT NULL,
    mis_open_url_template varchar(512),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    module_biobank boolean NOT NULL,
    module_blood_group_journal boolean NOT NULL,
    module_clinic_portal boolean NOT NULL,
    module_doctor_portal boolean NOT NULL,
    module_finance boolean NOT NULL,
    module_microbiology boolean NOT NULL,
    module_pathology_ext boolean NOT NULL,
    module_preanalytics boolean NOT NULL,
    module_qc boolean NOT NULL,
    module_queue boolean NOT NULL,
    module_reagents boolean NOT NULL,
    nc_group_rejections_daily boolean NOT NULL,
    nc_quality_manager_id uuid,
    nc_rejection_mode varchar(8) NOT NULL DEFAULT 'ALL',
    nc_rejection_reason_codes varchar(512),
    nc_reminder_days_before integer NOT NULL,
    order_number_mask varchar(64) NOT NULL,
    panic_phone varchar(32),
    path_double_sign_types varchar(128),
    pathology_cito_target_minutes integer NOT NULL,
    pathology_fixation_max_hours integer NOT NULL,
    pathology_fixation_min_hours integer NOT NULL,
    pathology_mirror_to_simplex_cabinet boolean NOT NULL,
    preprinted_barcodes boolean NOT NULL,
    progressive_release boolean NOT NULL,
    qc_enforcement_mode varchar(16) NOT NULL,
    qc_reroute_on_fail boolean NOT NULL,
    reagent_write_off boolean NOT NULL,
    receive_allows_uncollected boolean NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    report_footer text,
    report_templates_json text NOT NULL,
    report_unit_system varchar(16) NOT NULL DEFAULT 'AS_ENTERED',
    require_collect_checklist boolean NOT NULL,
    require_distribution_confirmation boolean NOT NULL,
    require_doctor_verification boolean NOT NULL,
    require_transfer_consent boolean NOT NULL,
    require_two_patient_identifiers boolean NOT NULL,
    reroute_on_offline_minutes integer NOT NULL,
    result_accept_window_days integer NOT NULL,
    result_publish_on varchar(16) NOT NULL DEFAULT 'RELEASED',
    rh_test_codes varchar(256) NOT NULL DEFAULT 'RH_FACTOR',
    routing_strategy varchar(24) NOT NULL DEFAULT 'PRIORITY_THEN_LOAD',
    simplified_process boolean NOT NULL,
    skip_reception_sources varchar(256),
    tat_stage_norms_json text,
    tenant_id uuid NOT NULL,
    verify_abnormal_in_group varchar(16) NOT NULL,
    verify_clean_orders_bulk boolean NOT NULL,
    verify_manual_in_group varchar(16) NOT NULL,
    verify_own_correction varchar(16) NOT NULL,
    verify_self_policy varchar(16) NOT NULL,
    working_hours varchar(128),
    CONSTRAINT pk_lab_settings PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_settings_critical_escalation_employee_id ON lab_settings (critical_escalation_employee_id);
CREATE INDEX IF NOT EXISTS ix_lab_settings_tenant_id ON lab_settings (tenant_id);

-- [ЛІС] lab_sop (LabSop)
CREATE TABLE IF NOT EXISTS lab_sop (
    id uuid NOT NULL,
    approved_by_id uuid,
    code varchar(64) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    description varchar(2000),
    document_url varchar(512),
    effective_from timestamp without time zone,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    review_due_at timestamp without time zone,
    status varchar(16) NOT NULL,
    target_code varchar(64),
    target_kind varchar(16),
    tenant_id uuid NOT NULL,
    title varchar(256) NOT NULL,
    version varchar(32) NOT NULL,
    CONSTRAINT pk_lab_sop PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_sop_tenant_id_code_version ON lab_sop (tenant_id, code, version);

-- [ЛІС] lab_sop_acknowledgement (LabSopAcknowledgement)
CREATE TABLE IF NOT EXISTS lab_sop_acknowledgement (
    id uuid NOT NULL,
    acknowledged_at timestamp without time zone NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    employee_id uuid NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    sop_code varchar(64) NOT NULL,
    sop_id uuid NOT NULL,
    sop_version varchar(32) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_sop_acknowledgement PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_sop_acknowledgement_employee_id ON lab_sop_acknowledgement (employee_id);
CREATE INDEX IF NOT EXISTS ix_lab_sop_acknowledgement_sop_id ON lab_sop_acknowledgement (sop_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_sop_acknowledgement_tenant_id_sop_id_employee_id ON lab_sop_acknowledgement (tenant_id, sop_id, employee_id);

-- [ЛІС] lab_staff_competency (LabStaffCompetency)
CREATE TABLE IF NOT EXISTS lab_staff_competency (
    id uuid NOT NULL,
    assessed_at timestamp without time zone NOT NULL,
    assessor_id uuid,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    employee_id uuid NOT NULL,
    is_active boolean NOT NULL,
    kind varchar(16) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    note varchar(512),
    record_state integer NOT NULL DEFAULT 2,
    target_code varchar(64) NOT NULL,
    tenant_id uuid NOT NULL,
    valid_until timestamp without time zone,
    CONSTRAINT pk_lab_staff_competency PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_staff_competency_employee_id ON lab_staff_competency (employee_id);
CREATE INDEX IF NOT EXISTS ix_lab_staff_competency_tenant_id_employee_id_kind_target_code ON lab_staff_competency (tenant_id, employee_id, kind, target_code);

-- [ЛІС] lab_stain_method (LabStainMethod)
CREATE TABLE IF NOT EXISTS lab_stain_method (
    id uuid NOT NULL,
    code varchar(32) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    is_ihc boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(128) NOT NULL,
    price numeric(18,2) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_stain_method PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_stain_method_tenant_id_code ON lab_stain_method (tenant_id, code);

-- [ЛІС] lab_stand_run (LabStandRun)
CREATE TABLE IF NOT EXISTS lab_stand_run (
    id uuid NOT NULL,
    business_day timestamp without time zone NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    days_filled integer NOT NULL,
    dry_run boolean NOT NULL,
    error varchar(2048),
    finished_at timestamp without time zone,
    kind varchar(24) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    orders_added integer NOT NULL,
    profile varchar(24) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    red_invariants varchar(1024),
    repaired integer NOT NULL,
    report_json text NOT NULL,
    run_id uuid NOT NULL,
    started_at timestamp without time zone NOT NULL,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    trigger varchar(16) NOT NULL,
    CONSTRAINT pk_lab_stand_run PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_stand_run_tenant_id_run_id ON lab_stand_run (tenant_id, run_id);
CREATE INDEX IF NOT EXISTS ix_lab_stand_run_tenant_id_started_at ON lab_stand_run (tenant_id, started_at);

-- [ЛІС] lab_stand_state (LabStandState)
CREATE TABLE IF NOT EXISTS lab_stand_state (
    code varchar(64) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    freeze_until timestamp without time zone,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    reason varchar(512),
    record_state integer NOT NULL DEFAULT 2,
    set_by varchar(256),
    CONSTRAINT pk_lab_stand_state PRIMARY KEY (code)
);

-- [ЛІС] lab_stat_daily (LabStatDaily)
CREATE TABLE IF NOT EXISTS lab_stat_daily (
    id uuid NOT NULL,
    analyzer_id uuid,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    day timestamp without time zone NOT NULL,
    department_id uuid,
    is_cito boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    package_code varchar(64),
    profile_id uuid,
    record_state integer NOT NULL DEFAULT 2,
    rejected integer NOT NULL,
    reruns integer NOT NULL,
    source varchar(16) NOT NULL,
    tat_p50 double precision,
    tat_p90 double precision,
    tenant_id uuid NOT NULL,
    test_code varchar(64),
    tests integer NOT NULL,
    CONSTRAINT pk_lab_stat_daily PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_stat_daily_department_id ON lab_stat_daily (department_id);
CREATE INDEX IF NOT EXISTS ix_lab_stat_daily_tenant_id_day ON lab_stat_daily (tenant_id, day);

-- [ЛІС] lab_stock_inventory (LabStockInventory)
CREATE TABLE IF NOT EXISTS lab_stock_inventory (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    division_id uuid,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    note varchar(1024),
    number varchar(32) NOT NULL,
    posted_at timestamp without time zone,
    posted_by_id uuid,
    record_state integer NOT NULL DEFAULT 2,
    started_at timestamp without time zone NOT NULL,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_stock_inventory PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_stock_inventory_tenant_id_number ON lab_stock_inventory (tenant_id, number);

-- [ЛІС] lab_stock_inventory_line (LabStockInventoryLine)
CREATE TABLE IF NOT EXISTS lab_stock_inventory_line (
    id uuid NOT NULL,
    counted_qty numeric(18,2),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    expected_qty numeric(18,2) NOT NULL,
    inventory_id uuid NOT NULL,
    item_id uuid NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    note varchar(512),
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_stock_inventory_line PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_stock_inventory_line_inventory_id ON lab_stock_inventory_line (inventory_id);
CREATE INDEX IF NOT EXISTS ix_lab_stock_inventory_line_tenant_id ON lab_stock_inventory_line (tenant_id);

-- [ЛІС] lab_stock_item (LabStockItem)
CREATE TABLE IF NOT EXISTS lab_stock_item (
    id uuid NOT NULL,
    catalog_number varchar(64),
    category varchar(16) NOT NULL,
    code varchar(32) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    pack_price numeric(18,2) NOT NULL,
    pack_size integer NOT NULL,
    reagent_item_id uuid,
    record_state integer NOT NULL DEFAULT 2,
    supplier varchar(256),
    tenant_id uuid NOT NULL,
    tube_type_id integer,
    unit varchar(32) NOT NULL,
    CONSTRAINT pk_lab_stock_item PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_stock_item_tenant_id_code ON lab_stock_item (tenant_id, code);

-- [ЛІС] lab_stock_level (LabStockLevel)
CREATE TABLE IF NOT EXISTS lab_stock_level (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    division_id uuid,
    item_id uuid NOT NULL,
    max_qty numeric(18,2) NOT NULL,
    min_qty numeric(18,2) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_stock_level PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_stock_level_tenant_id_item_id_division_id ON lab_stock_level (tenant_id, item_id, division_id);

-- [ЛІС] lab_stock_movement (LabStockMovement)
CREATE TABLE IF NOT EXISTS lab_stock_movement (
    id uuid NOT NULL,
    actor_id varchar(64),
    at timestamp without time zone NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    division_id uuid,
    document_number varchar(64),
    expiry_date timestamp without time zone,
    item_id uuid NOT NULL,
    kind varchar(24) NOT NULL,
    lot_number varchar(64),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    qty numeric(18,2) NOT NULL,
    reason varchar(512),
    record_state integer NOT NULL DEFAULT 2,
    related_id uuid,
    tenant_id uuid NOT NULL,
    unit_value numeric(18,2) NOT NULL,
    CONSTRAINT pk_lab_stock_movement PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_stock_movement_tenant_id_item_id_division_id ON lab_stock_movement (tenant_id, item_id, division_id);
CREATE INDEX IF NOT EXISTS ix_lab_stock_movement_tenant_id_kind_related_id ON lab_stock_movement (tenant_id, kind, related_id);

-- [ЛІС] lab_support_bot_chat (LabSupportBotChat)
CREATE TABLE IF NOT EXISTS lab_support_bot_chat (
    id uuid NOT NULL,
    channel varchar(16) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    display_name varchar(256),
    external_chat_id varchar(128) NOT NULL,
    last_message_at timestamp without time zone NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    request_id uuid,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_support_bot_chat PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_support_bot_chat_tenant_id_channel_external_chat_id ON lab_support_bot_chat (tenant_id, channel, external_chat_id);

-- [ЛІС] lab_support_bot_message (LabSupportBotMessage)
CREATE TABLE IF NOT EXISTS lab_support_bot_message (
    id uuid NOT NULL,
    channel varchar(16) NOT NULL,
    chat_id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    delivery_status varchar(16) NOT NULL,
    direction varchar(4) NOT NULL,
    error varchar(500),
    external_message_id varchar(128),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    request_id uuid,
    tenant_id uuid NOT NULL,
    text varchar(4000) NOT NULL,
    CONSTRAINT pk_lab_support_bot_message PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_support_bot_message_tenant_id_request_id ON lab_support_bot_message (tenant_id, request_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_support_bot_message_tenant_id_channel_direction_external_message_id ON lab_support_bot_message (tenant_id, channel, direction, external_message_id);

-- [ЛІС] lab_support_request (LabSupportRequest)
CREATE TABLE IF NOT EXISTS lab_support_request (
    id uuid NOT NULL,
    app_version varchar(32),
    author_id uuid NOT NULL,
    author_name varchar(256),
    browser varchar(300),
    closed_at timestamp without time zone,
    contact_email varchar(256),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    delivery_error varchar(500),
    delivery_status varchar(16) NOT NULL,
    description varchar(4000) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    number varchar(32) NOT NULL,
    phone varchar(64),
    recent_errors varchar(4000),
    record_state integer NOT NULL DEFAULT 2,
    responded_at timestamp without time zone,
    response_due_at timestamp without time zone NOT NULL,
    severity varchar(16) NOT NULL,
    status varchar(16) NOT NULL,
    subject varchar(300) NOT NULL,
    support_note varchar(4000),
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_support_request PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_support_request_tenant_id_number ON lab_support_request (tenant_id, number);
CREATE INDEX IF NOT EXISTS ix_lab_support_request_tenant_id_status_created_on ON lab_support_request (tenant_id, status, created_on);

-- [ЛІС] lab_susceptibility_result (LabSusceptibilityResult)
CREATE TABLE IF NOT EXISTS lab_susceptibility_result (
    id uuid NOT NULL,
    antibiotic_id integer NOT NULL,
    applied_rule_code varchar(32),
    breakpoint_id uuid,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    hidden_on_report boolean NOT NULL,
    interpretation varchar(4) NOT NULL,
    is_atu boolean NOT NULL,
    is_intrinsic_resistance boolean NOT NULL,
    isolate_id uuid NOT NULL,
    method varchar(32) NOT NULL,
    mic_value_mg_l double precision,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    overridden_by_id uuid,
    override_reason varchar(512),
    raw_interpretation varchar(4),
    record_state integer NOT NULL DEFAULT 2,
    rule_cancel_reason varchar(512),
    rule_cancelled boolean NOT NULL,
    rule_comment varchar(1024),
    tenant_id uuid NOT NULL,
    zone_diameter_mm double precision,
    CONSTRAINT pk_lab_susceptibility_result PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_susceptibility_result_antibiotic_id ON lab_susceptibility_result (antibiotic_id);
CREATE INDEX IF NOT EXISTS ix_lab_susceptibility_result_isolate_id ON lab_susceptibility_result (isolate_id);
CREATE INDEX IF NOT EXISTS ix_lab_susceptibility_result_tenant_id ON lab_susceptibility_result (tenant_id);

-- [ЛІС] lab_system_update (LabSystemUpdate)
CREATE TABLE IF NOT EXISTS lab_system_update (
    id uuid NOT NULL,
    backup_id uuid,
    changes_text text,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    data_preserved boolean,
    finished_at timestamp without time zone,
    from_version varchar(32),
    kind varchar(16) NOT NULL,
    message varchar(1000),
    migrations_text text,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    package_name varchar(256),
    package_sha256 varchar(64),
    record_state integer NOT NULL DEFAULT 2,
    snapshot_after_json text,
    snapshot_before_json text,
    source varchar(16) NOT NULL,
    started_at timestamp without time zone NOT NULL,
    tenant_id uuid NOT NULL,
    to_version varchar(32),
    CONSTRAINT pk_lab_system_update PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_system_update_tenant_id_started_at ON lab_system_update (tenant_id, started_at);

-- [ЛІС] lab_test_definition (LabTestDefinition)
CREATE TABLE IF NOT EXISTS lab_test_definition (
    id uuid NOT NULL,
    allow_free_text boolean NOT NULL,
    biomaterial_type_id integer NOT NULL,
    category varchar(64) NOT NULL,
    code varchar(64) NOT NULL,
    confidential_external_allowed boolean NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    decimal_places integer NOT NULL,
    delta_check_hours integer NOT NULL,
    delta_check_max_pct double precision,
    dropdown_options_json text,
    execution_weekdays varchar(32),
    formula text,
    is_active boolean NOT NULL,
    is_confidential boolean NOT NULL,
    is_qc_tracked boolean NOT NULL,
    lab_section_id uuid,
    loinc_code varchar(32),
    max_tests_per_tube integer,
    method_code varchar(64),
    method_id integer,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    name_en varchar(256),
    parent_test_code varchar(64),
    price numeric(18,2) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    required_volume_ml double precision,
    requires_manual_verification boolean NOT NULL,
    requires_separate_tube boolean NOT NULL,
    result_type varchar(16) NOT NULL,
    short_name varchar(64),
    tenant_id uuid NOT NULL,
    tube_compatibility_group varchar(32),
    tube_type_id integer,
    turnaround_hours integer,
    unit varchar(64) NOT NULL,
    unit_id integer,
    CONSTRAINT pk_lab_test_definition PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_test_definition_biomaterial_type_id ON lab_test_definition (biomaterial_type_id);
CREATE INDEX IF NOT EXISTS ix_lab_test_definition_lab_section_id ON lab_test_definition (lab_section_id);
CREATE INDEX IF NOT EXISTS ix_lab_test_definition_method_id ON lab_test_definition (method_id);
CREATE INDEX IF NOT EXISTS ix_lab_test_definition_tube_type_id ON lab_test_definition (tube_type_id);
CREATE INDEX IF NOT EXISTS ix_lab_test_definition_unit_id ON lab_test_definition (unit_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_test_definition_tenant_id_code ON lab_test_definition (tenant_id, code);

-- [ЛІС] lab_test_profile (LabTestProfile)
CREATE TABLE IF NOT EXISTS lab_test_profile (
    id uuid NOT NULL,
    category varchar(128) NOT NULL,
    code varchar(64) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    default_biomaterial_type_id integer,
    default_tube_type_id integer,
    ehealth_service_catalog_service_id uuid,
    fasting_required boolean NOT NULL,
    is_active boolean NOT NULL,
    is_confidential boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(512) NOT NULL,
    name_en varchar(512),
    organization_service_id uuid,
    price numeric(18,2) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    turnaround_hours integer NOT NULL,
    CONSTRAINT pk_lab_test_profile PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_test_profile_ehealth_service_catalog_service_id ON lab_test_profile (ehealth_service_catalog_service_id);
CREATE INDEX IF NOT EXISTS ix_lab_test_profile_organization_service_id ON lab_test_profile (organization_service_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_test_profile_tenant_id_code ON lab_test_profile (tenant_id, code);

-- [ЛІС] lab_test_profile_item (LabTestProfileItem)
CREATE TABLE IF NOT EXISTS lab_test_profile_item (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    display_order integer NOT NULL,
    is_default_selected boolean NOT NULL,
    is_required boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    profile_id uuid NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    test_id uuid NOT NULL,
    CONSTRAINT pk_lab_test_profile_item PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_test_profile_item_profile_id ON lab_test_profile_item (profile_id);
CREATE INDEX IF NOT EXISTS ix_lab_test_profile_item_tenant_id ON lab_test_profile_item (tenant_id);
CREATE INDEX IF NOT EXISTS ix_lab_test_profile_item_test_id ON lab_test_profile_item (test_id);

-- [ЛІС] lab_test_result (LabTestResult)
CREATE TABLE IF NOT EXISTS lab_test_result (
    id uuid NOT NULL,
    analyzer_flags varchar(64),
    analyzer_id uuid,
    annul_reason varchar(512),
    annulled_at timestamp without time zone,
    annulled_by_id uuid,
    applied_layer_id uuid,
    applied_layer_name varchar(256),
    auto_verify_block_reason varchar(512),
    calc_formula varchar(512),
    calc_inputs_json text,
    calibration_id uuid,
    calibration_warning varchar(512),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    crit_high double precision,
    crit_low double precision,
    delta_alert boolean NOT NULL,
    delta_percent double precision,
    dilution_factor double precision,
    entered_at timestamp without time zone NOT NULL,
    entered_by_id uuid,
    external_reference varchar(128),
    flag varchar(16) NOT NULL,
    instrument_value varchar(64),
    is_auto_verified boolean NOT NULL,
    is_calculated boolean NOT NULL,
    is_corrected boolean NOT NULL,
    measured_at timestamp without time zone,
    method_code varchar(64),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    norm_high double precision,
    norm_low double precision,
    numeric_value double precision,
    operator_comment varchar(1024),
    order_test_id uuid NOT NULL,
    out_of_linearity boolean NOT NULL,
    performer_id uuid,
    precheck_at timestamp without time zone,
    precheck_status varchar(16),
    previous_at timestamp without time zone,
    previous_value double precision,
    raw_message_id uuid,
    raw_value double precision,
    reagent_lot_id uuid,
    reagent_lot_number varchar(64),
    record_state integer NOT NULL DEFAULT 2,
    reference_display varchar(256) NOT NULL,
    report_text text,
    string_value varchar(512),
    tenant_id uuid NOT NULL,
    unit varchar(64),
    verification_comment varchar(1024),
    verification_mode varchar(24),
    verified_at timestamp without time zone,
    verified_by_id uuid,
    version integer NOT NULL,
    CONSTRAINT pk_lab_test_result PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_test_result_analyzer_id ON lab_test_result (analyzer_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_test_result_order_test_id ON lab_test_result (order_test_id);
CREATE INDEX IF NOT EXISTS ix_lab_test_result_tenant_id_entered_at ON lab_test_result (tenant_id, entered_at);
CREATE INDEX IF NOT EXISTS ix_lab_test_result_tenant_id_flag ON lab_test_result (tenant_id, flag);
CREATE INDEX IF NOT EXISTS ix_lab_test_result_tenant_id_raw_message_id ON lab_test_result (tenant_id, raw_message_id);
CREATE INDEX IF NOT EXISTS ix_lab_test_result_tenant_id_verified_at ON lab_test_result (tenant_id, verified_at);

-- [ЛІС] lab_test_synonym (LabTestSynonym)
CREATE TABLE IF NOT EXISTS lab_test_synonym (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    language varchar(8) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    synonym varchar(256) NOT NULL,
    tenant_id uuid NOT NULL,
    test_code varchar(64) NOT NULL,
    CONSTRAINT pk_lab_test_synonym PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_test_synonym_tenant_id_test_code_synonym ON lab_test_synonym (tenant_id, test_code, synonym);

-- [ЛІС] lab_transport_container (LabTransportContainer)
CREATE TABLE IF NOT EXISTS lab_transport_container (
    id uuid NOT NULL,
    barcode varchar(32) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    damaged_count integer NOT NULL,
    destination_department_id uuid NOT NULL,
    dispatched_at timestamp without time zone,
    dispatched_by_id uuid,
    extra_barcodes_json text,
    extra_count integer NOT NULL,
    is_cold_chain_violated boolean NOT NULL,
    manifest_id uuid,
    missing_count integer NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    notes text,
    origin_department_id uuid NOT NULL,
    packed_at timestamp without time zone,
    packed_by_id uuid,
    received_at timestamp without time zone,
    received_by_id uuid,
    record_state integer NOT NULL DEFAULT 2,
    returned_at timestamp without time zone,
    returned_by_id uuid,
    sealed_at timestamp without time zone,
    sealed_by_id uuid,
    status varchar(16) NOT NULL,
    temperature_receipt double precision,
    temperature_seal double precision,
    tenant_id uuid NOT NULL,
    type_id uuid NOT NULL,
    CONSTRAINT pk_lab_transport_container PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_transport_container_destination_department_id ON lab_transport_container (destination_department_id);
CREATE INDEX IF NOT EXISTS ix_lab_transport_container_manifest_id ON lab_transport_container (manifest_id);
CREATE INDEX IF NOT EXISTS ix_lab_transport_container_origin_department_id ON lab_transport_container (origin_department_id);
CREATE INDEX IF NOT EXISTS ix_lab_transport_container_type_id ON lab_transport_container (type_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_transport_container_tenant_id_barcode ON lab_transport_container (tenant_id, barcode);
CREATE INDEX IF NOT EXISTS ix_lab_transport_container_tenant_id_status ON lab_transport_container (tenant_id, status);

-- [ЛІС] lab_transport_container_event (LabTransportContainerEvent)
CREATE TABLE IF NOT EXISTS lab_transport_container_event (
    id uuid NOT NULL,
    at timestamp without time zone NOT NULL,
    container_id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    details varchar(1024),
    employee_id uuid,
    event_type varchar(16) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    position integer,
    record_state integer NOT NULL DEFAULT 2,
    sample_barcode varchar(32),
    temperature double precision,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_transport_container_event PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_transport_container_event_container_id ON lab_transport_container_event (container_id);
CREATE INDEX IF NOT EXISTS ix_lab_transport_container_event_tenant_id_container_id_at ON lab_transport_container_event (tenant_id, container_id, at);

-- [ЛІС] lab_transport_container_item (LabTransportContainerItem)
CREATE TABLE IF NOT EXISTS lab_transport_container_item (
    id uuid NOT NULL,
    barcode varchar(32) NOT NULL,
    container_id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    packed_at timestamp without time zone NOT NULL,
    packed_by_id uuid,
    position integer NOT NULL,
    received_at timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    sample_id uuid NOT NULL,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_transport_container_item PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_transport_container_item_container_id ON lab_transport_container_item (container_id);
CREATE INDEX IF NOT EXISTS ix_lab_transport_container_item_sample_id ON lab_transport_container_item (sample_id);
CREATE INDEX IF NOT EXISTS ix_lab_transport_container_item_tenant_id_sample_id ON lab_transport_container_item (tenant_id, sample_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_transport_container_item_tenant_id_container_id_position ON lab_transport_container_item (tenant_id, container_id, position);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_transport_container_item_tenant_id_container_id_sample_id ON lab_transport_container_item (tenant_id, container_id, sample_id);

-- [ЛІС] lab_transport_container_type (LabTransportContainerType)
CREATE TABLE IF NOT EXISTS lab_transport_container_type (
    id uuid NOT NULL,
    capacity integer NOT NULL,
    code varchar(64) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    is_reusable boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    temp_max_c double precision,
    temp_min_c double precision,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_transport_container_type PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_transport_container_type_tenant_id_code ON lab_transport_container_type (tenant_id, code);

-- [ЛІС] lab_tube_type (LabTubeType)
CREATE TABLE IF NOT EXISTS lab_tube_type (
    id integer NOT NULL,
    anticoagulant varchar(128),
    code varchar(64) NOT NULL,
    color_code varchar(16) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    inversions_count integer NOT NULL,
    is_active boolean NOT NULL,
    max_tests_per_tube integer,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    order_of_draw_index integer NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    usable_volume_ml double precision,
    volume_ml double precision NOT NULL,
    CONSTRAINT pk_lab_tube_type PRIMARY KEY (id)
);

-- [ЛІС] lab_unit (LabUnit)
CREATE TABLE IF NOT EXISTS lab_unit (
    id integer NOT NULL,
    code varchar(64) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    dimension varchar(32) NOT NULL,
    full_name varchar(256),
    is_active boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(64) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    sort_order integer NOT NULL,
    system_kind varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_unit PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_unit_tenant_id_code ON lab_unit (tenant_id, code);

-- [ЛІС] lab_unit_conversion (LabUnitConversion)
CREATE TABLE IF NOT EXISTS lab_unit_conversion (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    factor double precision NOT NULL,
    from_unit_id integer NOT NULL,
    is_active boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    note varchar(256),
    offset double precision NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    test_code varchar(64) NOT NULL,
    to_unit_id integer NOT NULL,
    CONSTRAINT pk_lab_unit_conversion PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_unit_conversion_from_unit_id ON lab_unit_conversion (from_unit_id);
CREATE INDEX IF NOT EXISTS ix_lab_unit_conversion_to_unit_id ON lab_unit_conversion (to_unit_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_unit_conversion_tenant_id_test_code_from_unit_id_to_unit_id ON lab_unit_conversion (tenant_id, test_code, from_unit_id, to_unit_id);

-- [ЛІС] lab_unmatched_result (LabUnmatchedResult)
CREATE TABLE IF NOT EXISTS lab_unmatched_result (
    id uuid NOT NULL,
    analyzer_code varchar(64) NOT NULL,
    analyzer_id uuid,
    barcode varchar(64) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    flags varchar(64),
    is_linked boolean NOT NULL,
    linked_order_test_id uuid,
    measured_at timestamp without time zone,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    raw_message_id uuid,
    reason varchar(512) NOT NULL,
    received_at timestamp without time zone NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    unit varchar(64),
    value varchar(128) NOT NULL,
    CONSTRAINT pk_lab_unmatched_result PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_unmatched_result_tenant_id ON lab_unmatched_result (tenant_id);

-- [ЛІС] lab_usage_daily (LabUsageDaily)
CREATE TABLE IF NOT EXISTS lab_usage_daily (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    day timestamp without time zone NOT NULL,
    distinct_users integer NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    peak_concurrent integer NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    requests bigint NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_usage_daily PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_usage_daily_tenant_id_day ON lab_usage_daily (tenant_id, day);

-- [ЛІС] lab_user_preference (LabUserPreference)
CREATE TABLE IF NOT EXISTS lab_user_preference (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    employee_id uuid NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    pref_key varchar(64) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    value_json text NOT NULL,
    CONSTRAINT pk_lab_user_preference PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_user_preference_tenant_id_employee_id_pref_key ON lab_user_preference (tenant_id, employee_id, pref_key);

-- [ЛІС] lab_webhook_delivery (LabWebhookDelivery)
CREATE TABLE IF NOT EXISTS lab_webhook_delivery (
    id uuid NOT NULL,
    attempts integer NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    delivered_at timestamp without time zone,
    event varchar(64) NOT NULL,
    event_at timestamp without time zone NOT NULL,
    event_id uuid NOT NULL,
    http_status integer,
    is_test boolean NOT NULL,
    last_error varchar(512),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    next_attempt_at timestamp without time zone,
    order_id uuid,
    record_state integer NOT NULL DEFAULT 2,
    status varchar(16) NOT NULL,
    subscription_id uuid NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_webhook_delivery PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_webhook_delivery_tenant_id_status_next_attempt_at ON lab_webhook_delivery (tenant_id, status, next_attempt_at);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_webhook_delivery_tenant_id_subscription_id_event_id ON lab_webhook_delivery (tenant_id, subscription_id, event_id);

-- [ЛІС] lab_webhook_subscription (LabWebhookSubscription)
CREATE TABLE IF NOT EXISTS lab_webhook_subscription (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    cursor_at timestamp without time zone NOT NULL,
    events_json varchar(2000) NOT NULL,
    is_active boolean NOT NULL,
    last_delivered_at timestamp without time zone,
    last_error varchar(512),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    secret varchar(128) NOT NULL,
    secret_hint varchar(8) NOT NULL,
    tenant_id uuid NOT NULL,
    url varchar(1024) NOT NULL,
    CONSTRAINT pk_lab_webhook_subscription PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_webhook_subscription_tenant_id ON lab_webhook_subscription (tenant_id);

-- [ЛІС] lab_work_calendar (LabWorkCalendarDay)
CREATE TABLE IF NOT EXISTS lab_work_calendar (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    day timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    kind varchar(16) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256),
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_work_calendar PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_work_calendar_tenant_id_day ON lab_work_calendar (tenant_id, day);

-- [ЛІС] lab_work_rack (LabWorkRack)
CREATE TABLE IF NOT EXISTS lab_work_rack (
    id uuid NOT NULL,
    analyzer_id uuid,
    code varchar(64) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    department_id uuid,
    is_active boolean NOT NULL,
    kind varchar(16) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    positions_count integer NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_work_rack PRIMARY KEY (id)
);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_work_rack_tenant_id_code ON lab_work_rack (tenant_id, code);

-- [ЛІС] lab_work_rack_position (LabWorkRackPosition)
CREATE TABLE IF NOT EXISTS lab_work_rack_position (
    id uuid NOT NULL,
    barcode varchar(32) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    placed_at timestamp without time zone NOT NULL,
    placed_by_id uuid,
    position integer NOT NULL,
    rack_id uuid NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    released_at timestamp without time zone,
    sample_id uuid NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_work_rack_position PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_work_rack_position_rack_id ON lab_work_rack_position (rack_id);
CREATE INDEX IF NOT EXISTS ix_lab_work_rack_position_sample_id ON lab_work_rack_position (sample_id);
CREATE INDEX IF NOT EXISTS ix_lab_work_rack_position_tenant_id_rack_id_position_released_at ON lab_work_rack_position (tenant_id, rack_id, position, released_at);

-- [ЛІС] lab_workflow_template (LabWorkflowTemplate)
CREATE TABLE IF NOT EXISTS lab_workflow_template (
    tenant_id uuid NOT NULL,
    code varchar(32) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    stages_json text NOT NULL,
    CONSTRAINT pk_lab_workflow_template PRIMARY KEY (tenant_id, code)
);
CREATE INDEX IF NOT EXISTS ix_lab_workflow_template_tenant_id ON lab_workflow_template (tenant_id);

-- [ЛІС] lab_worklist_batch (LabWorklistBatch)
CREATE TABLE IF NOT EXISTS lab_worklist_batch (
    id uuid NOT NULL,
    analyzer_id uuid,
    batch_code varchar(64) NOT NULL,
    created_by uuid NOT NULL,
    created_by_id uuid,
    created_on timestamp without time zone NOT NULL,
    items_json text NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_worklist_batch PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_worklist_batch_tenant_id ON lab_worklist_batch (tenant_id);

-- [MedLink-new] mis_organization_address (MisOrganizationAddress)
CREATE TABLE IF NOT EXISTS mis_organization_address (
    mis_organization_id varchar(64) NOT NULL,
    base_url varchar(512) NOT NULL,
    created_on timestamp without time zone NOT NULL,
    modified_on timestamp without time zone,
    CONSTRAINT pk_mis_organization_address PRIMARY KEY (mis_organization_id)
);

-- [ЛІС] ord_order_identifier (OrdOrderIdentifier)
CREATE TABLE IF NOT EXISTS ord_order_identifier (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_id uuid NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    system varchar(128) NOT NULL,
    tenant_id uuid NOT NULL,
    value varchar(256) NOT NULL,
    CONSTRAINT pk_ord_order_identifier PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_ord_order_identifier_order_id ON ord_order_identifier (order_id);
CREATE INDEX IF NOT EXISTS ix_ord_order_identifier_tenant_id_system_value ON ord_order_identifier (tenant_id, system, value);

-- [ЛІС] ord_patient (OrdPatient)
CREATE TABLE IF NOT EXISTS ord_patient (
    id uuid NOT NULL,
    birthday timestamp without time zone,
    caption varchar(300),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    email varchar(129),
    first_name_latin varchar(100),
    gender_id uuid,
    ipn varchar(10),
    last_name varchar(100),
    last_name_latin varchar(100),
    location varchar(250),
    middle_name varchar(100),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(100),
    phone varchar(50),
    record_state integer NOT NULL DEFAULT 2,
    sex varchar(8) NOT NULL DEFAULT 'unknown',
    subscribed_to_notifications boolean NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_ord_patient PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_ord_patient_tenant_id_caption ON ord_patient (tenant_id, caption);
CREATE INDEX IF NOT EXISTS ix_ord_patient_tenant_id_last_name_name ON ord_patient (tenant_id, last_name, name);

-- [ЛІС] ord_patient_identifier (OrdPatientIdentifier)
CREATE TABLE IF NOT EXISTS ord_patient_identifier (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    patient_id uuid NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    system varchar(128) NOT NULL,
    tenant_id uuid NOT NULL,
    value varchar(256) NOT NULL,
    CONSTRAINT pk_ord_patient_identifier PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_ord_patient_identifier_patient_id ON ord_patient_identifier (patient_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_ord_patient_identifier_tenant_id_system_value ON ord_patient_identifier (tenant_id, system, value);

-- [ЛІС] ord_patient_insurance (OrdPatientInsurance)
CREATE TABLE IF NOT EXISTS ord_patient_insurance (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    is_active boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    note varchar(512),
    patient_card_id uuid NOT NULL,
    payer_id uuid NOT NULL,
    policy_number varchar(64) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    valid_from timestamp without time zone,
    valid_to timestamp without time zone,
    CONSTRAINT pk_ord_patient_insurance PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_ord_patient_insurance_patient_card_id ON ord_patient_insurance (patient_card_id);
CREATE INDEX IF NOT EXISTS ix_ord_patient_insurance_payer_id ON ord_patient_insurance (payer_id);
CREATE INDEX IF NOT EXISTS ix_ord_patient_insurance_tenant_id ON ord_patient_insurance (tenant_id);

-- [ЛІС] ord_requester (OrdRequester)
CREATE TABLE IF NOT EXISTS ord_requester (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    identifiers jsonb NOT NULL DEFAULT '[]'::jsonb,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    organization varchar(256),
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_ord_requester PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_ord_requester_tenant_id ON ord_requester (tenant_id);

-- [ЛІС] tn_division (TnDivision)
CREATE TABLE IF NOT EXISTS tn_division (
    id uuid NOT NULL,
    address text,
    code varchar(10) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    department_type_id uuid,
    is_active boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name text NOT NULL,
    phone varchar(32),
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    type varchar(32) NOT NULL,
    CONSTRAINT pk_tn_division PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_tn_division_department_type_id ON tn_division (department_type_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_tn_division_tenant_id_code ON tn_division (tenant_id, code);

-- [ЛІС] tn_requisites (TnRequisites)
CREATE TABLE IF NOT EXISTS tn_requisites (
    tenant_id uuid NOT NULL,
    address varchar(512),
    edrpou varchar(16),
    email varchar(128),
    legal_name varchar(256) NOT NULL,
    license_number varchar(128),
    logo_url text,
    phone varchar(32),
    CONSTRAINT pk_tn_requisites PRIMARY KEY (tenant_id)
);
CREATE INDEX IF NOT EXISTS ix_tn_requisites_tenant_id ON tn_requisites (tenant_id);

-- [ЛІС] tn_sequence (TnSequence)
CREATE TABLE IF NOT EXISTS tn_sequence (
    tenant_id uuid NOT NULL,
    key varchar(128) NOT NULL,
    scope_key varchar(32) NOT NULL,
    value bigint NOT NULL,
    CONSTRAINT pk_tn_sequence PRIMARY KEY (tenant_id, key, scope_key)
);
CREATE INDEX IF NOT EXISTS ix_tn_sequence_tenant_id ON tn_sequence (tenant_id);

-- [ЛІС] tn_settings (TnSettings)
CREATE TABLE IF NOT EXISTS tn_settings (
    tenant_id uuid NOT NULL,
    criticality_color_markers text,
    decimal_separator varchar(1),
    ehealth_client_id uuid,
    ehealth_legal_entity_id uuid,
    date_format varchar(32),
    default_form_language varchar(8),
    status_color_markers text,
    CONSTRAINT pk_tn_settings PRIMARY KEY (tenant_id)
);
CREATE INDEX IF NOT EXISTS ix_tn_settings_tenant_id ON tn_settings (tenant_id);

-- [ЛІС] tn_tenant (TnTenant)
CREATE TABLE IF NOT EXISTS tn_tenant (
    id uuid NOT NULL,
    created_at timestamp without time zone NOT NULL,
    name varchar(300) NOT NULL,
    time_zone varchar(64) NOT NULL,
    type varchar(16) NOT NULL,
    CONSTRAINT pk_tn_tenant PRIMARY KEY (id)
);

-- ----------------------------------------------------------------------------- зовнішні ключі
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_cdn_employee_speciality_employee_id') THEN ALTER TABLE cdn_employee_speciality ADD CONSTRAINT fk_cdn_employee_speciality_employee_id FOREIGN KEY (employee_id) REFERENCES org_employee (id); END IF; END $$; -- → [MedLink]
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_cdn_employee_speciality_speciality_id') THEN ALTER TABLE cdn_employee_speciality ADD CONSTRAINT fk_cdn_employee_speciality_speciality_id FOREIGN KEY (speciality_id) REFERENCES cdn_speciality (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_cdn_speciality_parent_id') THEN ALTER TABLE cdn_speciality ADD CONSTRAINT fk_cdn_speciality_parent_id FOREIGN KEY (parent_id) REFERENCES cdn_speciality (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_cdn_speciality_ehealth_evomis_map_ehealth_speciality_id') THEN ALTER TABLE cdn_speciality_ehealth_evomis_map ADD CONSTRAINT fk_cdn_speciality_ehealth_evomis_map_ehealth_speciality_id FOREIGN KEY (ehealth_speciality_id) REFERENCES ehd_dictionary (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_cdn_speciality_ehealth_evomis_map_evo_speciality_id') THEN ALTER TABLE cdn_speciality_ehealth_evomis_map ADD CONSTRAINT fk_cdn_speciality_ehealth_evomis_map_evo_speciality_id FOREIGN KEY (evo_speciality_id) REFERENCES cdn_speciality (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_ehd_accreditation_organization_id') THEN ALTER TABLE ehd_accreditation ADD CONSTRAINT fk_ehd_accreditation_organization_id FOREIGN KEY (organization_id) REFERENCES org_organization (id); END IF; END $$; -- → [MedLink]
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_ehd_address_organization_id') THEN ALTER TABLE ehd_address ADD CONSTRAINT fk_ehd_address_organization_id FOREIGN KEY (organization_id) REFERENCES org_organization (id); END IF; END $$; -- → [MedLink]
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_ehd_archive_organization_id') THEN ALTER TABLE ehd_archive ADD CONSTRAINT fk_ehd_archive_organization_id FOREIGN KEY (organization_id) REFERENCES org_organization (id); END IF; END $$; -- → [MedLink]
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_ehd_division_department_id') THEN ALTER TABLE ehd_division ADD CONSTRAINT fk_ehd_division_department_id FOREIGN KEY (department_id) REFERENCES org_department (id); END IF; END $$; -- → [MedLink]
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_ehd_division_organization_id') THEN ALTER TABLE ehd_division ADD CONSTRAINT fk_ehd_division_organization_id FOREIGN KEY (organization_id) REFERENCES org_organization (id); END IF; END $$; -- → [MedLink]
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_ehd_document_organization_id') THEN ALTER TABLE ehd_document ADD CONSTRAINT fk_ehd_document_organization_id FOREIGN KEY (organization_id) REFERENCES org_organization (id); END IF; END $$; -- → [MedLink]
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_ehd_employee_employee_id') THEN ALTER TABLE ehd_employee ADD CONSTRAINT fk_ehd_employee_employee_id FOREIGN KEY (employee_id) REFERENCES org_employee (id); END IF; END $$; -- → [MedLink]
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_ehd_employee_health_care_service_employee_id') THEN ALTER TABLE ehd_employee_health_care_service ADD CONSTRAINT fk_ehd_employee_health_care_service_employee_id FOREIGN KEY (employee_id) REFERENCES ehd_employee (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_ehd_employee_health_care_service_health_care_service_id') THEN ALTER TABLE ehd_employee_health_care_service ADD CONSTRAINT fk_ehd_employee_health_care_service_health_care_service_id FOREIGN KEY (health_care_service_id) REFERENCES ehd_health_care_service (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_ehd_employee_profile_employee_id') THEN ALTER TABLE ehd_employee_profile ADD CONSTRAINT fk_ehd_employee_profile_employee_id FOREIGN KEY (employee_id) REFERENCES org_employee (id); END IF; END $$; -- → [MedLink]
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_ehd_license_organization_id') THEN ALTER TABLE ehd_license ADD CONSTRAINT fk_ehd_license_organization_id FOREIGN KEY (organization_id) REFERENCES org_organization (id); END IF; END $$; -- → [MedLink]
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_ehd_organization_accreditation_id') THEN ALTER TABLE ehd_organization ADD CONSTRAINT fk_ehd_organization_accreditation_id FOREIGN KEY (accreditation_id) REFERENCES ehd_accreditation (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_ehd_organization_organization_id') THEN ALTER TABLE ehd_organization ADD CONSTRAINT fk_ehd_organization_organization_id FOREIGN KEY (organization_id) REFERENCES org_organization (id); END IF; END $$; -- → [MedLink]
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_ehd_organization_owner_id') THEN ALTER TABLE ehd_organization ADD CONSTRAINT fk_ehd_organization_owner_id FOREIGN KEY (owner_id) REFERENCES ehd_person (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_ehd_person_organization_id') THEN ALTER TABLE ehd_person ADD CONSTRAINT fk_ehd_person_organization_id FOREIGN KEY (organization_id) REFERENCES org_organization (id); END IF; END $$; -- → [MedLink]
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_ehd_phone_organization_id') THEN ALTER TABLE ehd_phone ADD CONSTRAINT fk_ehd_phone_organization_id FOREIGN KEY (organization_id) REFERENCES org_organization (id); END IF; END $$; -- → [MedLink]
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_ehd_speciality_entity_id') THEN ALTER TABLE ehd_speciality ADD CONSTRAINT fk_ehd_speciality_entity_id FOREIGN KEY (entity_id) REFERENCES ehd_employee (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_id_membership_tenant_id') THEN ALTER TABLE id_membership ADD CONSTRAINT fk_id_membership_tenant_id FOREIGN KEY (tenant_id) REFERENCES tn_tenant (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_id_membership_division_division_id') THEN ALTER TABLE id_membership_division ADD CONSTRAINT fk_id_membership_division_division_id FOREIGN KEY (division_id) REFERENCES tn_division (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_id_membership_division_membership_id') THEN ALTER TABLE id_membership_division ADD CONSTRAINT fk_id_membership_division_membership_id FOREIGN KEY (membership_id) REFERENCES id_membership (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_id_membership_division_tenant_id') THEN ALTER TABLE id_membership_division ADD CONSTRAINT fk_id_membership_division_tenant_id FOREIGN KEY (tenant_id) REFERENCES tn_tenant (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_id_membership_role_membership_id') THEN ALTER TABLE id_membership_role ADD CONSTRAINT fk_id_membership_role_membership_id FOREIGN KEY (membership_id) REFERENCES id_membership (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_id_membership_role_role_id') THEN ALTER TABLE id_membership_role ADD CONSTRAINT fk_id_membership_role_role_id FOREIGN KEY (role_id) REFERENCES id_role (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_id_membership_role_tenant_id') THEN ALTER TABLE id_membership_role ADD CONSTRAINT fk_id_membership_role_tenant_id FOREIGN KEY (tenant_id) REFERENCES tn_tenant (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_id_role_tenant_id') THEN ALTER TABLE id_role ADD CONSTRAINT fk_id_role_tenant_id FOREIGN KEY (tenant_id) REFERENCES tn_tenant (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_id_role_permission_permission_code') THEN ALTER TABLE id_role_permission ADD CONSTRAINT fk_id_role_permission_permission_code FOREIGN KEY (permission_code) REFERENCES id_permission (code) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_id_role_permission_role_id') THEN ALTER TABLE id_role_permission ADD CONSTRAINT fk_id_role_permission_role_id FOREIGN KEY (role_id) REFERENCES id_role (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_id_role_permission_tenant_id') THEN ALTER TABLE id_role_permission ADD CONSTRAINT fk_id_role_permission_tenant_id FOREIGN KEY (tenant_id) REFERENCES tn_tenant (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_id_user_default_tenant_id') THEN ALTER TABLE id_user ADD CONSTRAINT fk_id_user_default_tenant_id FOREIGN KEY (default_tenant_id) REFERENCES tn_tenant (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_analyzer_analyzer_type_id') THEN ALTER TABLE lab_analyzer ADD CONSTRAINT fk_lab_analyzer_analyzer_type_id FOREIGN KEY (analyzer_type_id) REFERENCES lab_analyzer_type (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_analyzer_connector_id') THEN ALTER TABLE lab_analyzer ADD CONSTRAINT fk_lab_analyzer_connector_id FOREIGN KEY (connector_id) REFERENCES lab_connector_installation (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_analyzer_department_id') THEN ALTER TABLE lab_analyzer ADD CONSTRAINT fk_lab_analyzer_department_id FOREIGN KEY (department_id) REFERENCES tn_division (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_analyzer_lockout_analyzer_id') THEN ALTER TABLE lab_analyzer_lockout ADD CONSTRAINT fk_lab_analyzer_lockout_analyzer_id FOREIGN KEY (analyzer_id) REFERENCES lab_analyzer (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_analyzer_message_analyzer_id') THEN ALTER TABLE lab_analyzer_message ADD CONSTRAINT fk_lab_analyzer_message_analyzer_id FOREIGN KEY (analyzer_id) REFERENCES lab_analyzer (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_analyzer_parameter_map_analyzer_id') THEN ALTER TABLE lab_analyzer_parameter_map ADD CONSTRAINT fk_lab_analyzer_parameter_map_analyzer_id FOREIGN KEY (analyzer_id) REFERENCES lab_analyzer (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_analyzer_service_analyzer_id') THEN ALTER TABLE lab_analyzer_service ADD CONSTRAINT fk_lab_analyzer_service_analyzer_id FOREIGN KEY (analyzer_id) REFERENCES lab_analyzer (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_analyzer_service_profile_id') THEN ALTER TABLE lab_analyzer_service ADD CONSTRAINT fk_lab_analyzer_service_profile_id FOREIGN KEY (profile_id) REFERENCES lab_test_profile (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_archive_cell_rack_id') THEN ALTER TABLE lab_archive_cell ADD CONSTRAINT fk_lab_archive_cell_rack_id FOREIGN KEY (rack_id) REFERENCES lab_archive_rack (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_archive_cell_sample_id') THEN ALTER TABLE lab_archive_cell ADD CONSTRAINT fk_lab_archive_cell_sample_id FOREIGN KEY (sample_id) REFERENCES lab_order_sample (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_calibration_analyzer_id') THEN ALTER TABLE lab_calibration ADD CONSTRAINT fk_lab_calibration_analyzer_id FOREIGN KEY (analyzer_id) REFERENCES lab_analyzer (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_calibration_reagent_lot_id') THEN ALTER TABLE lab_calibration ADD CONSTRAINT fk_lab_calibration_reagent_lot_id FOREIGN KEY (reagent_lot_id) REFERENCES lab_reagent_lot (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_cash_register_department_id') THEN ALTER TABLE lab_cash_register ADD CONSTRAINT fk_lab_cash_register_department_id FOREIGN KEY (department_id) REFERENCES tn_division (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_cash_shift_register_id') THEN ALTER TABLE lab_cash_shift ADD CONSTRAINT fk_lab_cash_shift_register_id FOREIGN KEY (register_id) REFERENCES lab_cash_register (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_collection_point_profile_courier_route_id') THEN ALTER TABLE lab_collection_point_profile ADD CONSTRAINT fk_lab_collection_point_profile_courier_route_id FOREIGN KEY (courier_route_id) REFERENCES lab_courier_route (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_collection_point_profile_division_id') THEN ALTER TABLE lab_collection_point_profile ADD CONSTRAINT fk_lab_collection_point_profile_division_id FOREIGN KEY (division_id) REFERENCES tn_division (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_courier_checkpoint_department_id') THEN ALTER TABLE lab_courier_checkpoint ADD CONSTRAINT fk_lab_courier_checkpoint_department_id FOREIGN KEY (department_id) REFERENCES tn_division (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_courier_checkpoint_manifest_id') THEN ALTER TABLE lab_courier_checkpoint ADD CONSTRAINT fk_lab_courier_checkpoint_manifest_id FOREIGN KEY (manifest_id) REFERENCES lab_sample_logistics (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_courier_route_point_department_id') THEN ALTER TABLE lab_courier_route_point ADD CONSTRAINT fk_lab_courier_route_point_department_id FOREIGN KEY (department_id) REFERENCES tn_division (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_courier_route_point_route_id') THEN ALTER TABLE lab_courier_route_point ADD CONSTRAINT fk_lab_courier_route_point_route_id FOREIGN KEY (route_id) REFERENCES lab_courier_route (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_critical_alert_doctor_employee_id') THEN ALTER TABLE lab_critical_alert ADD CONSTRAINT fk_lab_critical_alert_doctor_employee_id FOREIGN KEY (doctor_employee_id) REFERENCES org_employee (id); END IF; END $$; -- → [MedLink]
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_critical_alert_patient_id') THEN ALTER TABLE lab_critical_alert ADD CONSTRAINT fk_lab_critical_alert_patient_id FOREIGN KEY (patient_id) REFERENCES ord_patient (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_culture_order_order_id') THEN ALTER TABLE lab_culture_order ADD CONSTRAINT fk_lab_culture_order_order_id FOREIGN KEY (order_id) REFERENCES lab_order (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_culture_order_order_test_id') THEN ALTER TABLE lab_culture_order ADD CONSTRAINT fk_lab_culture_order_order_test_id FOREIGN KEY (order_test_id) REFERENCES lab_order_test (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_duty_shift_employee_id') THEN ALTER TABLE lab_duty_shift ADD CONSTRAINT fk_lab_duty_shift_employee_id FOREIGN KEY (employee_id) REFERENCES org_employee (id) ON DELETE CASCADE; END IF; END $$; -- → [MedLink]
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_ehealth_specimen_sample_id') THEN ALTER TABLE lab_ehealth_specimen ADD CONSTRAINT fk_lab_ehealth_specimen_sample_id FOREIGN KEY (sample_id) REFERENCES lab_order_sample (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_ehealth_submission_order_id') THEN ALTER TABLE lab_ehealth_submission ADD CONSTRAINT fk_lab_ehealth_submission_order_id FOREIGN KEY (order_id) REFERENCES lab_order (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_employee_settings_employee_id') THEN ALTER TABLE lab_employee_settings ADD CONSTRAINT fk_lab_employee_settings_employee_id FOREIGN KEY (employee_id) REFERENCES org_employee (id) ON DELETE CASCADE; END IF; END $$; -- → [MedLink]
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_eqa_analyte_program_id') THEN ALTER TABLE lab_eqa_analyte ADD CONSTRAINT fk_lab_eqa_analyte_program_id FOREIGN KEY (program_id) REFERENCES lab_eqa_program (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_eqa_result_analyte_id') THEN ALTER TABLE lab_eqa_result ADD CONSTRAINT fk_lab_eqa_result_analyte_id FOREIGN KEY (analyte_id) REFERENCES lab_eqa_analyte (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_eqa_result_sample_id') THEN ALTER TABLE lab_eqa_result ADD CONSTRAINT fk_lab_eqa_result_sample_id FOREIGN KEY (sample_id) REFERENCES lab_eqa_sample (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_eqa_round_program_id') THEN ALTER TABLE lab_eqa_round ADD CONSTRAINT fk_lab_eqa_round_program_id FOREIGN KEY (program_id) REFERENCES lab_eqa_program (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_eqa_sample_round_id') THEN ALTER TABLE lab_eqa_sample ADD CONSTRAINT fk_lab_eqa_sample_round_id FOREIGN KEY (round_id) REFERENCES lab_eqa_round (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_eucast_breakpoint_antibiotic_id') THEN ALTER TABLE lab_eucast_breakpoint ADD CONSTRAINT fk_lab_eucast_breakpoint_antibiotic_id FOREIGN KEY (antibiotic_id) REFERENCES lab_antibiotic (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_eucast_breakpoint_organism_id') THEN ALTER TABLE lab_eucast_breakpoint ADD CONSTRAINT fk_lab_eucast_breakpoint_organism_id FOREIGN KEY (organism_id) REFERENCES lab_micro_organism (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_fhir_service_request_order_id') THEN ALTER TABLE lab_fhir_service_request ADD CONSTRAINT fk_lab_fhir_service_request_order_id FOREIGN KEY (order_id) REFERENCES lab_order (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_fiscal_receipt_payment_id') THEN ALTER TABLE lab_fiscal_receipt ADD CONSTRAINT fk_lab_fiscal_receipt_payment_id FOREIGN KEY (payment_id) REFERENCES lab_payment (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_intervention_map_intervention_id') THEN ALTER TABLE lab_intervention_map ADD CONSTRAINT fk_lab_intervention_map_intervention_id FOREIGN KEY (intervention_id) REFERENCES lab_ehealth_intervention (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_intervention_map_profile_id') THEN ALTER TABLE lab_intervention_map ADD CONSTRAINT fk_lab_intervention_map_profile_id FOREIGN KEY (profile_id) REFERENCES lab_test_profile (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_intervention_map_proposal_profile_id') THEN ALTER TABLE lab_intervention_map_proposal ADD CONSTRAINT fk_lab_intervention_map_proposal_profile_id FOREIGN KEY (profile_id) REFERENCES lab_test_profile (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_intervention_map_test_map_id') THEN ALTER TABLE lab_intervention_map_test ADD CONSTRAINT fk_lab_intervention_map_test_map_id FOREIGN KEY (map_id) REFERENCES lab_intervention_map (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_intervention_map_test_test_id') THEN ALTER TABLE lab_intervention_map_test ADD CONSTRAINT fk_lab_intervention_map_test_test_id FOREIGN KEY (test_id) REFERENCES lab_test_definition (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_invoice_payer_id') THEN ALTER TABLE lab_invoice ADD CONSTRAINT fk_lab_invoice_payer_id FOREIGN KEY (payer_id) REFERENCES lab_payer (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_isolate_culture_order_id') THEN ALTER TABLE lab_isolate ADD CONSTRAINT fk_lab_isolate_culture_order_id FOREIGN KEY (culture_order_id) REFERENCES lab_culture_order (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_isolate_organism_id') THEN ALTER TABLE lab_isolate ADD CONSTRAINT fk_lab_isolate_organism_id FOREIGN KEY (organism_id) REFERENCES lab_micro_organism (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_mail_attachment_card_id') THEN ALTER TABLE lab_mail_attachment ADD CONSTRAINT fk_lab_mail_attachment_card_id FOREIGN KEY (card_id) REFERENCES lab_mail_card (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_mail_reply_card_id') THEN ALTER TABLE lab_mail_reply ADD CONSTRAINT fk_lab_mail_reply_card_id FOREIGN KEY (card_id) REFERENCES lab_mail_card (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_mis_referral_occurrence_schedule_id') THEN ALTER TABLE lab_mis_referral_occurrence ADD CONSTRAINT fk_lab_mis_referral_occurrence_schedule_id FOREIGN KEY (schedule_id) REFERENCES lab_mis_referral_schedule (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_order_department_id') THEN ALTER TABLE lab_order ADD CONSTRAINT fk_lab_order_department_id FOREIGN KEY (department_id) REFERENCES tn_division (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_order_diagnostic_report_id') THEN ALTER TABLE lab_order ADD CONSTRAINT fk_lab_order_diagnostic_report_id FOREIGN KEY (diagnostic_report_id) REFERENCES mis_diagnostic_report (id); END IF; END $$; -- → [MedLink]
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_order_doctor_id') THEN ALTER TABLE lab_order ADD CONSTRAINT fk_lab_order_doctor_id FOREIGN KEY (doctor_id) REFERENCES org_employee (id); END IF; END $$; -- → [MedLink]
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_order_ehealth_referral_id') THEN ALTER TABLE lab_order ADD CONSTRAINT fk_lab_order_ehealth_referral_id FOREIGN KEY (ehealth_referral_id) REFERENCES ehe_incoming_medical_referral (id); END IF; END $$; -- → [MedLink]
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_order_paper_referral_id') THEN ALTER TABLE lab_order ADD CONSTRAINT fk_lab_order_paper_referral_id FOREIGN KEY (paper_referral_id) REFERENCES ehe_paper_medical_referral (id); END IF; END $$; -- → [MedLink]
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_order_patient_id') THEN ALTER TABLE lab_order ADD CONSTRAINT fk_lab_order_patient_id FOREIGN KEY (patient_id) REFERENCES ord_patient (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_order_payer_id') THEN ALTER TABLE lab_order ADD CONSTRAINT fk_lab_order_payer_id FOREIGN KEY (payer_id) REFERENCES lab_payer (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_order_requester_id') THEN ALTER TABLE lab_order ADD CONSTRAINT fk_lab_order_requester_id FOREIGN KEY (requester_id) REFERENCES ord_requester (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_order_attachment_order_id') THEN ALTER TABLE lab_order_attachment ADD CONSTRAINT fk_lab_order_attachment_order_id FOREIGN KEY (order_id) REFERENCES lab_order (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_order_charge_order_id') THEN ALTER TABLE lab_order_charge ADD CONSTRAINT fk_lab_order_charge_order_id FOREIGN KEY (order_id) REFERENCES lab_order (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_order_charge_payer_id') THEN ALTER TABLE lab_order_charge ADD CONSTRAINT fk_lab_order_charge_payer_id FOREIGN KEY (payer_id) REFERENCES lab_payer (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_order_consent_order_id') THEN ALTER TABLE lab_order_consent ADD CONSTRAINT fk_lab_order_consent_order_id FOREIGN KEY (order_id) REFERENCES lab_order (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_order_item_intervention_id') THEN ALTER TABLE lab_order_item ADD CONSTRAINT fk_lab_order_item_intervention_id FOREIGN KEY (intervention_id) REFERENCES lab_ehealth_intervention (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_order_item_order_id') THEN ALTER TABLE lab_order_item ADD CONSTRAINT fk_lab_order_item_order_id FOREIGN KEY (order_id) REFERENCES lab_order (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_order_item_profile_id') THEN ALTER TABLE lab_order_item ADD CONSTRAINT fk_lab_order_item_profile_id FOREIGN KEY (profile_id) REFERENCES lab_test_profile (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_order_item_indicator_item_id') THEN ALTER TABLE lab_order_item_indicator ADD CONSTRAINT fk_lab_order_item_indicator_item_id FOREIGN KEY (item_id) REFERENCES lab_order_item (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_order_sample_biomaterial_type_id') THEN ALTER TABLE lab_order_sample ADD CONSTRAINT fk_lab_order_sample_biomaterial_type_id FOREIGN KEY (biomaterial_type_id) REFERENCES lab_biomaterial_type (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_order_sample_lab_section_id') THEN ALTER TABLE lab_order_sample ADD CONSTRAINT fk_lab_order_sample_lab_section_id FOREIGN KEY (lab_section_id) REFERENCES lab_section (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_order_sample_order_id') THEN ALTER TABLE lab_order_sample ADD CONSTRAINT fk_lab_order_sample_order_id FOREIGN KEY (order_id) REFERENCES lab_order (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_order_sample_parent_sample_id') THEN ALTER TABLE lab_order_sample ADD CONSTRAINT fk_lab_order_sample_parent_sample_id FOREIGN KEY (parent_sample_id) REFERENCES lab_order_sample (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_order_sample_tube_type_id') THEN ALTER TABLE lab_order_sample ADD CONSTRAINT fk_lab_order_sample_tube_type_id FOREIGN KEY (tube_type_id) REFERENCES lab_tube_type (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_order_test_assigned_analyzer_id') THEN ALTER TABLE lab_order_test ADD CONSTRAINT fk_lab_order_test_assigned_analyzer_id FOREIGN KEY (assigned_analyzer_id) REFERENCES lab_analyzer (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_order_test_order_id') THEN ALTER TABLE lab_order_test ADD CONSTRAINT fk_lab_order_test_order_id FOREIGN KEY (order_id) REFERENCES lab_order (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_order_test_performer_id') THEN ALTER TABLE lab_order_test ADD CONSTRAINT fk_lab_order_test_performer_id FOREIGN KEY (performer_id) REFERENCES lab_performer (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_order_test_profile_id') THEN ALTER TABLE lab_order_test ADD CONSTRAINT fk_lab_order_test_profile_id FOREIGN KEY (profile_id) REFERENCES lab_test_profile (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_order_test_sample_id') THEN ALTER TABLE lab_order_test ADD CONSTRAINT fk_lab_order_test_sample_id FOREIGN KEY (sample_id) REFERENCES lab_order_sample (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_order_test_test_id') THEN ALTER TABLE lab_order_test ADD CONSTRAINT fk_lab_order_test_test_id FOREIGN KEY (test_id) REFERENCES lab_test_definition (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_path_block_object_id') THEN ALTER TABLE lab_path_block ADD CONSTRAINT fk_lab_path_block_object_id FOREIGN KEY (object_id) REFERENCES lab_path_object (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_path_block_room_id') THEN ALTER TABLE lab_path_block ADD CONSTRAINT fk_lab_path_block_room_id FOREIGN KEY (room_id) REFERENCES lab_path_storage_room (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_path_ihc_result_report_id') THEN ALTER TABLE lab_path_ihc_result ADD CONSTRAINT fk_lab_path_ihc_result_report_id FOREIGN KEY (report_id) REFERENCES lab_path_report (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_path_referral_assistant_id') THEN ALTER TABLE lab_path_referral ADD CONSTRAINT fk_lab_path_referral_assistant_id FOREIGN KEY (assistant_id) REFERENCES org_employee (id); END IF; END $$; -- → [MedLink]
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_path_referral_order_id') THEN ALTER TABLE lab_path_referral ADD CONSTRAINT fk_lab_path_referral_order_id FOREIGN KEY (order_id) REFERENCES lab_order (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_path_referral_pathologist_id') THEN ALTER TABLE lab_path_referral ADD CONSTRAINT fk_lab_path_referral_pathologist_id FOREIGN KEY (pathologist_id) REFERENCES org_employee (id); END IF; END $$; -- → [MedLink]
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_path_sendout_performer_id') THEN ALTER TABLE lab_path_sendout ADD CONSTRAINT fk_lab_path_sendout_performer_id FOREIGN KEY (performer_id) REFERENCES lab_performer (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_path_slide_block_id') THEN ALTER TABLE lab_path_slide ADD CONSTRAINT fk_lab_path_slide_block_id FOREIGN KEY (block_id) REFERENCES lab_path_block (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_patient_consent_patient_id') THEN ALTER TABLE lab_patient_consent ADD CONSTRAINT fk_lab_patient_consent_patient_id FOREIGN KEY (patient_id) REFERENCES ord_patient (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_patient_merge_source_patient_id') THEN ALTER TABLE lab_patient_merge ADD CONSTRAINT fk_lab_patient_merge_source_patient_id FOREIGN KEY (source_patient_id) REFERENCES ord_patient (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_patient_merge_target_patient_id') THEN ALTER TABLE lab_patient_merge ADD CONSTRAINT fk_lab_patient_merge_target_patient_id FOREIGN KEY (target_patient_id) REFERENCES ord_patient (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_patient_messenger_link_patient_id') THEN ALTER TABLE lab_patient_messenger_link ADD CONSTRAINT fk_lab_patient_messenger_link_patient_id FOREIGN KEY (patient_id) REFERENCES ord_patient (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_patient_notification_recipient_employee_id') THEN ALTER TABLE lab_patient_notification ADD CONSTRAINT fk_lab_patient_notification_recipient_employee_id FOREIGN KEY (recipient_employee_id) REFERENCES org_employee (id); END IF; END $$; -- → [MedLink]
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_payer_price_list_id') THEN ALTER TABLE lab_payer ADD CONSTRAINT fk_lab_payer_price_list_id FOREIGN KEY (price_list_id) REFERENCES lab_price_list (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_payment_order_id') THEN ALTER TABLE lab_payment ADD CONSTRAINT fk_lab_payment_order_id FOREIGN KEY (order_id) REFERENCES lab_order (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_performer_department_id') THEN ALTER TABLE lab_performer ADD CONSTRAINT fk_lab_performer_department_id FOREIGN KEY (department_id) REFERENCES tn_division (id) ON DELETE SET NULL; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_performer_evaluation_performer_id') THEN ALTER TABLE lab_performer_evaluation ADD CONSTRAINT fk_lab_performer_evaluation_performer_id FOREIGN KEY (performer_id) REFERENCES lab_performer (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_performer_invoice_performer_id') THEN ALTER TABLE lab_performer_invoice ADD CONSTRAINT fk_lab_performer_invoice_performer_id FOREIGN KEY (performer_id) REFERENCES lab_performer (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_performer_invoice_line_invoice_id') THEN ALTER TABLE lab_performer_invoice_line ADD CONSTRAINT fk_lab_performer_invoice_line_invoice_id FOREIGN KEY (invoice_id) REFERENCES lab_performer_invoice (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_performer_invoice_line_send_out_item_id') THEN ALTER TABLE lab_performer_invoice_line ADD CONSTRAINT fk_lab_performer_invoice_line_send_out_item_id FOREIGN KEY (send_out_item_id) REFERENCES lab_send_out_item (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_performer_test_performer_id') THEN ALTER TABLE lab_performer_test ADD CONSTRAINT fk_lab_performer_test_performer_id FOREIGN KEY (performer_id) REFERENCES lab_performer (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_performer_test_test_id') THEN ALTER TABLE lab_performer_test ADD CONSTRAINT fk_lab_performer_test_test_id FOREIGN KEY (test_id) REFERENCES lab_test_definition (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_plate_well_run_id') THEN ALTER TABLE lab_plate_well ADD CONSTRAINT fk_lab_plate_well_run_id FOREIGN KEY (run_id) REFERENCES lab_plate_run (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_preauth_patient_id') THEN ALTER TABLE lab_preauth ADD CONSTRAINT fk_lab_preauth_patient_id FOREIGN KEY (patient_id) REFERENCES ord_patient (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_preauth_patient_insurance_id') THEN ALTER TABLE lab_preauth ADD CONSTRAINT fk_lab_preauth_patient_insurance_id FOREIGN KEY (patient_insurance_id) REFERENCES ord_patient_insurance (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_preauth_payer_id') THEN ALTER TABLE lab_preauth ADD CONSTRAINT fk_lab_preauth_payer_id FOREIGN KEY (payer_id) REFERENCES lab_payer (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_preauth_item_preauth_id') THEN ALTER TABLE lab_preauth_item ADD CONSTRAINT fk_lab_preauth_item_preauth_id FOREIGN KEY (preauth_id) REFERENCES lab_preauth (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_price_list_item_price_list_id') THEN ALTER TABLE lab_price_list_item ADD CONSTRAINT fk_lab_price_list_item_price_list_id FOREIGN KEY (price_list_id) REFERENCES lab_price_list (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_price_package_price_list_id') THEN ALTER TABLE lab_price_package ADD CONSTRAINT fk_lab_price_package_price_list_id FOREIGN KEY (price_list_id) REFERENCES lab_price_list (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_purchase_request_line_request_id') THEN ALTER TABLE lab_purchase_request_line ADD CONSTRAINT fk_lab_purchase_request_line_request_id FOREIGN KEY (request_id) REFERENCES lab_purchase_request (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_qc_material_analyzer_id') THEN ALTER TABLE lab_qc_material ADD CONSTRAINT fk_lab_qc_material_analyzer_id FOREIGN KEY (analyzer_id) REFERENCES lab_analyzer (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_qc_result_qc_material_id') THEN ALTER TABLE lab_qc_result ADD CONSTRAINT fk_lab_qc_result_qc_material_id FOREIGN KEY (qc_material_id) REFERENCES lab_qc_material (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_qc_target_qc_material_id') THEN ALTER TABLE lab_qc_target ADD CONSTRAINT fk_lab_qc_target_qc_material_id FOREIGN KEY (qc_material_id) REFERENCES lab_qc_material (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_queue_ticket_patient_id') THEN ALTER TABLE lab_queue_ticket ADD CONSTRAINT fk_lab_queue_ticket_patient_id FOREIGN KEY (patient_id) REFERENCES ord_patient (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_reagent_consumption_lot_id') THEN ALTER TABLE lab_reagent_consumption ADD CONSTRAINT fk_lab_reagent_consumption_lot_id FOREIGN KEY (lot_id) REFERENCES lab_reagent_lot (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_reagent_lot_analyzer_id') THEN ALTER TABLE lab_reagent_lot ADD CONSTRAINT fk_lab_reagent_lot_analyzer_id FOREIGN KEY (analyzer_id) REFERENCES lab_analyzer (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_reg_entry_journal_id') THEN ALTER TABLE lab_reg_entry ADD CONSTRAINT fk_lab_reg_entry_journal_id FOREIGN KEY (journal_id) REFERENCES lab_reg_journal (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_reg_journal_lab_section_id') THEN ALTER TABLE lab_reg_journal ADD CONSTRAINT fk_lab_reg_journal_lab_section_id FOREIGN KEY (lab_section_id) REFERENCES lab_section (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_reg_number_change_entry_id') THEN ALTER TABLE lab_reg_number_change ADD CONSTRAINT fk_lab_reg_number_change_entry_id FOREIGN KEY (entry_id) REFERENCES lab_reg_entry (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_report_archive_order_id') THEN ALTER TABLE lab_report_archive ADD CONSTRAINT fk_lab_report_archive_order_id FOREIGN KEY (order_id) REFERENCES lab_order (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_report_conclusion_interpreter_employee_id') THEN ALTER TABLE lab_report_conclusion ADD CONSTRAINT fk_lab_report_conclusion_interpreter_employee_id FOREIGN KEY (interpreter_employee_id) REFERENCES org_employee (id); END IF; END $$; -- → [MedLink]
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_report_conclusion_order_id') THEN ALTER TABLE lab_report_conclusion ADD CONSTRAINT fk_lab_report_conclusion_order_id FOREIGN KEY (order_id) REFERENCES lab_order (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_report_conclusion_performer_employee_id') THEN ALTER TABLE lab_report_conclusion ADD CONSTRAINT fk_lab_report_conclusion_performer_employee_id FOREIGN KEY (performer_employee_id) REFERENCES org_employee (id); END IF; END $$; -- → [MedLink]
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_report_run_patient_id') THEN ALTER TABLE lab_report_run ADD CONSTRAINT fk_lab_report_run_patient_id FOREIGN KEY (patient_id) REFERENCES ord_patient (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_reserve_barcode_range_division_id') THEN ALTER TABLE lab_reserve_barcode_range ADD CONSTRAINT fk_lab_reserve_barcode_range_division_id FOREIGN KEY (division_id) REFERENCES tn_division (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_result_attempt_order_test_id') THEN ALTER TABLE lab_result_attempt ADD CONSTRAINT fk_lab_result_attempt_order_test_id FOREIGN KEY (order_test_id) REFERENCES lab_order_test (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_sample_logistics_destination_department_id') THEN ALTER TABLE lab_sample_logistics ADD CONSTRAINT fk_lab_sample_logistics_destination_department_id FOREIGN KEY (destination_department_id) REFERENCES tn_division (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_sample_logistics_origin_department_id') THEN ALTER TABLE lab_sample_logistics ADD CONSTRAINT fk_lab_sample_logistics_origin_department_id FOREIGN KEY (origin_department_id) REFERENCES tn_division (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_sample_logistics_item_logistics_id') THEN ALTER TABLE lab_sample_logistics_item ADD CONSTRAINT fk_lab_sample_logistics_item_logistics_id FOREIGN KEY (logistics_id) REFERENCES lab_sample_logistics (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_sample_logistics_item_sample_id') THEN ALTER TABLE lab_sample_logistics_item ADD CONSTRAINT fk_lab_sample_logistics_item_sample_id FOREIGN KEY (sample_id) REFERENCES lab_order_sample (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_sample_stage_event_sample_id') THEN ALTER TABLE lab_sample_stage_event ADD CONSTRAINT fk_lab_sample_stage_event_sample_id FOREIGN KEY (sample_id) REFERENCES lab_order_sample (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_section_department_id') THEN ALTER TABLE lab_section ADD CONSTRAINT fk_lab_section_department_id FOREIGN KEY (department_id) REFERENCES tn_division (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_section_journal_entry_lab_section_id') THEN ALTER TABLE lab_section_journal_entry ADD CONSTRAINT fk_lab_section_journal_entry_lab_section_id FOREIGN KEY (lab_section_id) REFERENCES lab_section (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_section_journal_entry_order_id') THEN ALTER TABLE lab_section_journal_entry ADD CONSTRAINT fk_lab_section_journal_entry_order_id FOREIGN KEY (order_id) REFERENCES lab_order (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_section_journal_entry_sample_id') THEN ALTER TABLE lab_section_journal_entry ADD CONSTRAINT fk_lab_section_journal_entry_sample_id FOREIGN KEY (sample_id) REFERENCES lab_order_sample (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_send_out_performer_id') THEN ALTER TABLE lab_send_out ADD CONSTRAINT fk_lab_send_out_performer_id FOREIGN KEY (performer_id) REFERENCES lab_performer (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_send_out_item_order_test_id') THEN ALTER TABLE lab_send_out_item ADD CONSTRAINT fk_lab_send_out_item_order_test_id FOREIGN KEY (order_test_id) REFERENCES lab_order_test (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_send_out_item_sample_id') THEN ALTER TABLE lab_send_out_item ADD CONSTRAINT fk_lab_send_out_item_sample_id FOREIGN KEY (sample_id) REFERENCES lab_order_sample (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_send_out_item_send_out_id') THEN ALTER TABLE lab_send_out_item ADD CONSTRAINT fk_lab_send_out_item_send_out_id FOREIGN KEY (send_out_id) REFERENCES lab_send_out (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_settings_critical_escalation_employee_id') THEN ALTER TABLE lab_settings ADD CONSTRAINT fk_lab_settings_critical_escalation_employee_id FOREIGN KEY (critical_escalation_employee_id) REFERENCES org_employee (id); END IF; END $$; -- → [MedLink]
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_sop_acknowledgement_employee_id') THEN ALTER TABLE lab_sop_acknowledgement ADD CONSTRAINT fk_lab_sop_acknowledgement_employee_id FOREIGN KEY (employee_id) REFERENCES org_employee (id) ON DELETE CASCADE; END IF; END $$; -- → [MedLink]
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_sop_acknowledgement_sop_id') THEN ALTER TABLE lab_sop_acknowledgement ADD CONSTRAINT fk_lab_sop_acknowledgement_sop_id FOREIGN KEY (sop_id) REFERENCES lab_sop (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_staff_competency_employee_id') THEN ALTER TABLE lab_staff_competency ADD CONSTRAINT fk_lab_staff_competency_employee_id FOREIGN KEY (employee_id) REFERENCES org_employee (id) ON DELETE CASCADE; END IF; END $$; -- → [MedLink]
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_stat_daily_department_id') THEN ALTER TABLE lab_stat_daily ADD CONSTRAINT fk_lab_stat_daily_department_id FOREIGN KEY (department_id) REFERENCES tn_division (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_stock_inventory_line_inventory_id') THEN ALTER TABLE lab_stock_inventory_line ADD CONSTRAINT fk_lab_stock_inventory_line_inventory_id FOREIGN KEY (inventory_id) REFERENCES lab_stock_inventory (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_susceptibility_result_antibiotic_id') THEN ALTER TABLE lab_susceptibility_result ADD CONSTRAINT fk_lab_susceptibility_result_antibiotic_id FOREIGN KEY (antibiotic_id) REFERENCES lab_antibiotic (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_susceptibility_result_isolate_id') THEN ALTER TABLE lab_susceptibility_result ADD CONSTRAINT fk_lab_susceptibility_result_isolate_id FOREIGN KEY (isolate_id) REFERENCES lab_isolate (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_test_definition_biomaterial_type_id') THEN ALTER TABLE lab_test_definition ADD CONSTRAINT fk_lab_test_definition_biomaterial_type_id FOREIGN KEY (biomaterial_type_id) REFERENCES lab_biomaterial_type (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_test_definition_lab_section_id') THEN ALTER TABLE lab_test_definition ADD CONSTRAINT fk_lab_test_definition_lab_section_id FOREIGN KEY (lab_section_id) REFERENCES lab_section (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_test_definition_method_id') THEN ALTER TABLE lab_test_definition ADD CONSTRAINT fk_lab_test_definition_method_id FOREIGN KEY (method_id) REFERENCES lab_method_type (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_test_definition_tube_type_id') THEN ALTER TABLE lab_test_definition ADD CONSTRAINT fk_lab_test_definition_tube_type_id FOREIGN KEY (tube_type_id) REFERENCES lab_tube_type (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_test_definition_unit_id') THEN ALTER TABLE lab_test_definition ADD CONSTRAINT fk_lab_test_definition_unit_id FOREIGN KEY (unit_id) REFERENCES lab_unit (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_test_profile_ehealth_service_catalog_service_id') THEN ALTER TABLE lab_test_profile ADD CONSTRAINT fk_lab_test_profile_ehealth_service_catalog_service_id FOREIGN KEY (ehealth_service_catalog_service_id) REFERENCES ehe_service_catalog_service (id); END IF; END $$; -- → [MedLink]
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_test_profile_organization_service_id') THEN ALTER TABLE lab_test_profile ADD CONSTRAINT fk_lab_test_profile_organization_service_id FOREIGN KEY (organization_service_id) REFERENCES org_organization_service (id); END IF; END $$; -- → [MedLink]
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_test_profile_item_profile_id') THEN ALTER TABLE lab_test_profile_item ADD CONSTRAINT fk_lab_test_profile_item_profile_id FOREIGN KEY (profile_id) REFERENCES lab_test_profile (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_test_profile_item_test_id') THEN ALTER TABLE lab_test_profile_item ADD CONSTRAINT fk_lab_test_profile_item_test_id FOREIGN KEY (test_id) REFERENCES lab_test_definition (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_test_result_analyzer_id') THEN ALTER TABLE lab_test_result ADD CONSTRAINT fk_lab_test_result_analyzer_id FOREIGN KEY (analyzer_id) REFERENCES lab_analyzer (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_test_result_order_test_id') THEN ALTER TABLE lab_test_result ADD CONSTRAINT fk_lab_test_result_order_test_id FOREIGN KEY (order_test_id) REFERENCES lab_order_test (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_transport_container_destination_department_id') THEN ALTER TABLE lab_transport_container ADD CONSTRAINT fk_lab_transport_container_destination_department_id FOREIGN KEY (destination_department_id) REFERENCES tn_division (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_transport_container_manifest_id') THEN ALTER TABLE lab_transport_container ADD CONSTRAINT fk_lab_transport_container_manifest_id FOREIGN KEY (manifest_id) REFERENCES lab_sample_logistics (id) ON DELETE SET NULL; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_transport_container_origin_department_id') THEN ALTER TABLE lab_transport_container ADD CONSTRAINT fk_lab_transport_container_origin_department_id FOREIGN KEY (origin_department_id) REFERENCES tn_division (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_transport_container_type_id') THEN ALTER TABLE lab_transport_container ADD CONSTRAINT fk_lab_transport_container_type_id FOREIGN KEY (type_id) REFERENCES lab_transport_container_type (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_transport_container_event_container_id') THEN ALTER TABLE lab_transport_container_event ADD CONSTRAINT fk_lab_transport_container_event_container_id FOREIGN KEY (container_id) REFERENCES lab_transport_container (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_transport_container_item_container_id') THEN ALTER TABLE lab_transport_container_item ADD CONSTRAINT fk_lab_transport_container_item_container_id FOREIGN KEY (container_id) REFERENCES lab_transport_container (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_transport_container_item_sample_id') THEN ALTER TABLE lab_transport_container_item ADD CONSTRAINT fk_lab_transport_container_item_sample_id FOREIGN KEY (sample_id) REFERENCES lab_order_sample (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_unit_conversion_from_unit_id') THEN ALTER TABLE lab_unit_conversion ADD CONSTRAINT fk_lab_unit_conversion_from_unit_id FOREIGN KEY (from_unit_id) REFERENCES lab_unit (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_unit_conversion_to_unit_id') THEN ALTER TABLE lab_unit_conversion ADD CONSTRAINT fk_lab_unit_conversion_to_unit_id FOREIGN KEY (to_unit_id) REFERENCES lab_unit (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_work_rack_position_rack_id') THEN ALTER TABLE lab_work_rack_position ADD CONSTRAINT fk_lab_work_rack_position_rack_id FOREIGN KEY (rack_id) REFERENCES lab_work_rack (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_work_rack_position_sample_id') THEN ALTER TABLE lab_work_rack_position ADD CONSTRAINT fk_lab_work_rack_position_sample_id FOREIGN KEY (sample_id) REFERENCES lab_order_sample (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_ord_order_identifier_order_id') THEN ALTER TABLE ord_order_identifier ADD CONSTRAINT fk_ord_order_identifier_order_id FOREIGN KEY (order_id) REFERENCES lab_order (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_ord_order_identifier_tenant_id') THEN ALTER TABLE ord_order_identifier ADD CONSTRAINT fk_ord_order_identifier_tenant_id FOREIGN KEY (tenant_id) REFERENCES tn_tenant (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_ord_patient_tenant_id') THEN ALTER TABLE ord_patient ADD CONSTRAINT fk_ord_patient_tenant_id FOREIGN KEY (tenant_id) REFERENCES tn_tenant (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_ord_patient_identifier_patient_id') THEN ALTER TABLE ord_patient_identifier ADD CONSTRAINT fk_ord_patient_identifier_patient_id FOREIGN KEY (patient_id) REFERENCES ord_patient (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_ord_patient_identifier_tenant_id') THEN ALTER TABLE ord_patient_identifier ADD CONSTRAINT fk_ord_patient_identifier_tenant_id FOREIGN KEY (tenant_id) REFERENCES tn_tenant (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_ord_patient_insurance_patient_card_id') THEN ALTER TABLE ord_patient_insurance ADD CONSTRAINT fk_ord_patient_insurance_patient_card_id FOREIGN KEY (patient_card_id) REFERENCES ord_patient (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_ord_patient_insurance_payer_id') THEN ALTER TABLE ord_patient_insurance ADD CONSTRAINT fk_ord_patient_insurance_payer_id FOREIGN KEY (payer_id) REFERENCES lab_payer (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_ord_patient_insurance_tenant_id') THEN ALTER TABLE ord_patient_insurance ADD CONSTRAINT fk_ord_patient_insurance_tenant_id FOREIGN KEY (tenant_id) REFERENCES tn_tenant (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_ord_requester_tenant_id') THEN ALTER TABLE ord_requester ADD CONSTRAINT fk_ord_requester_tenant_id FOREIGN KEY (tenant_id) REFERENCES tn_tenant (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_tn_division_department_type_id') THEN ALTER TABLE tn_division ADD CONSTRAINT fk_tn_division_department_type_id FOREIGN KEY (department_type_id) REFERENCES cmn_enum_record (id); END IF; END $$; -- → [MedLink]
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_tn_division_tenant_id') THEN ALTER TABLE tn_division ADD CONSTRAINT fk_tn_division_tenant_id FOREIGN KEY (tenant_id) REFERENCES tn_tenant (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_tn_requisites_tenant_id') THEN ALTER TABLE tn_requisites ADD CONSTRAINT fk_tn_requisites_tenant_id FOREIGN KEY (tenant_id) REFERENCES tn_tenant (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_tn_sequence_tenant_id') THEN ALTER TABLE tn_sequence ADD CONSTRAINT fk_tn_sequence_tenant_id FOREIGN KEY (tenant_id) REFERENCES tn_tenant (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_tn_settings_tenant_id') THEN ALTER TABLE tn_settings ADD CONSTRAINT fk_tn_settings_tenant_id FOREIGN KEY (tenant_id) REFERENCES tn_tenant (id) ON DELETE CASCADE; END IF; END $$;

COMMIT;
