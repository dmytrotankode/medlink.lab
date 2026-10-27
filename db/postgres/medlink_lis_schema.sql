-- =============================================================================
-- MedLink LIS — схема модуля «Лабораторія» для PostgreSQL (evomis). Згенеровано з EF-моделі ЛІС.
-- Дата генерації: 2026-10-25. Не редагувати вручну — перегенерувати: --export-pg-ddl.
-- [MedLink]  — таблиця evomis, не створюється (наведено колонки, які використовує ЛІС).
-- [MedLink+] — колонки, які ЛІС додає до таблиці evomis.
-- [ЛІС]      — таблиця модуля, створюється цим скриптом.
-- [MedLink-new] — нова загальна сутність МІС (пропонується до ядра MedLink), створюється цим скриптом.
-- =============================================================================
BEGIN;

-- ----------------------------------------------------------------------------- [MedLink]
-- [MedLink] cmn_enum_record: id, caption, code, created_by, created_on, enum_type, modified_by, modified_on, parent_id, record_state, value_type
-- [MedLink] cmn_person: id, birthday, caption, created_by, created_on, description, email, gender_id, ipn, last_name, location, middle_name, modified_by, modified_on, name, no_ipn, phone, record_state, subscribed_to_notifications, user_id
-- [MedLink] ehe_incoming_medical_referral: id, caption, complete_date_in_ehealth, completed_with_item_entity_id, completed_with_item_entity_name, created_by, created_on, ehealth_id, expiration_date, medical_referral_category_id, medical_service_program_id, modified_by, modified_on, patient_card_id, patient_instruction, patient_short_name, priority_id, processing_status_in_ehealth_id, record_state, reg_date, reg_number, requester_id, service_catalog_service_id, status_id, take_in_work_date, tenant_id
-- [MedLink] ehe_paper_medical_referral: id, caption, created_by, created_on, description, modified_by, modified_on, patient_card_id, processed_date, record_state, reg_date, reg_number, requester_employee_name, requester_legal_entity_edrpou, requester_legal_entity_name, status, tenant_id
-- [MedLink] ehe_service_catalog_service: id, caption, code, created_by, created_on, ehealth_id, inserted_at_in_ehealth, is_active, is_composition, medical_referral_category_id, modified_by, modified_on, name, record_state, request_allowed
-- [MedLink] mis_diagnostic_report: id, caption, comment, created_by, created_on, description, diagnostic_report_category_id, division_id, document_type_id, effective_date_time_end, effective_date_time_start, ehealth_id, ehealth_incoming_medical_referral_id, ehealth_service_catalog_service_id, is_performer_string, is_primary_source, issued_at, legal_entity_id, modified_by, modified_on, patient_card_id, performer_id, performer_string, record_state, recorded_by_id, reg_date, reg_number, status, tenant_id
-- [MedLink] mis_patient_insurance: id, created_by, created_on, is_active, modified_by, modified_on, note, patient_card_id, payer_id, policy_number, record_state, tenant_id, valid_from, valid_to
-- [MedLink] org_employee: id, caption, created_by, created_on, department_id, department_section_id, has_schedule_with_partner, membership_id, modified_by, modified_on, person_id, position_type_id, record_state, tenant_id, working_start_date
-- [MedLink] org_organization_service: id, caption, duration, price, profile_id, tenant_id
-- [MedLink] sys_application_row_level_right: id, caption, created_by, created_on, entity_name, hierarchy_field_name, is_active, is_hierarchical, modified_by, modified_on, record_state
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

-- [ЛІС] id_membership (IdMembership)
CREATE TABLE IF NOT EXISTS id_membership (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    department_id uuid,
    is_active boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    position_name varchar(256),
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    user_id uuid NOT NULL,
    CONSTRAINT pk_id_membership PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_id_membership_department_id ON id_membership (department_id);
CREATE INDEX IF NOT EXISTS ix_id_membership_user_id ON id_membership (user_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_id_membership_tenant_id_user_id ON id_membership (tenant_id, user_id);

-- [ЛІС] id_membership_division (IdMembershipDivision)
CREATE TABLE IF NOT EXISTS id_membership_division (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    division_id uuid NOT NULL,
    membership_id uuid NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_id_membership_division PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_id_membership_division_division_id ON id_membership_division (division_id);
CREATE INDEX IF NOT EXISTS ix_id_membership_division_membership_id ON id_membership_division (membership_id);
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

-- [ЛІС] lab_analyzer (LabAnalyzer)
CREATE TABLE IF NOT EXISTS lab_analyzer (
    id uuid NOT NULL,
    analyzer_type_id integer NOT NULL,
    auto_query_orders boolean NOT NULL,
    baud_rate integer NOT NULL,
    code varchar(64) NOT NULL,
    com_port varchar(32),
    connection_mode varchar(8) NOT NULL,
    connector_id uuid,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    data_bits integer NOT NULL,
    department_id uuid,
    file_path varchar(512),
    file_poll_sec integer NOT NULL,
    flow_control varchar(16) NOT NULL,
    is_active boolean NOT NULL,
    is_online boolean NOT NULL,
    is_tcp_server boolean NOT NULL,
    last_error varchar(1024),
    last_message_at timestamp without time zone,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
    parity varchar(8) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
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
CREATE INDEX IF NOT EXISTS ix_lab_analyzer_message_tenant_id ON lab_analyzer_message (tenant_id);

-- [ЛІС] lab_analyzer_parameter_map (LabAnalyzerParameterMap)
CREATE TABLE IF NOT EXISTS lab_analyzer_parameter_map (
    id uuid NOT NULL,
    analyzer_code varchar(64) NOT NULL,
    analyzer_id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    factor double precision NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    offset double precision NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    test_code varchar(64) NOT NULL,
    unit_override varchar(64),
    CONSTRAINT pk_lab_analyzer_parameter_map PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_analyzer_parameter_map_analyzer_id ON lab_analyzer_parameter_map (analyzer_id);
CREATE INDEX IF NOT EXISTS ix_lab_analyzer_parameter_map_tenant_id ON lab_analyzer_parameter_map (tenant_id);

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
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_analyzer_type PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_analyzer_type_tenant_id ON lab_analyzer_type (tenant_id);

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
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_antibiotic PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_antibiotic_tenant_id ON lab_antibiotic (tenant_id);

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
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_biomaterial_type PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_biomaterial_type_tenant_id ON lab_biomaterial_type (tenant_id);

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

-- [ЛІС] lab_culture_order (LabCultureOrder)
CREATE TABLE IF NOT EXISTS lab_culture_order (
    id uuid NOT NULL,
    cfu_per_ml varchar(64),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    culture_medium varchar(128) NOT NULL,
    final_microscopy_description text,
    growth_detected boolean,
    growth_intensity varchar(16),
    incubation_hours_recommended integer NOT NULL,
    incubation_start timestamp without time zone NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_id uuid NOT NULL,
    order_test_id uuid NOT NULL,
    preliminary_report text,
    record_state integer NOT NULL DEFAULT 2,
    specimen_locus varchar(128),
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_culture_order PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_culture_order_order_id ON lab_culture_order (order_id);
CREATE INDEX IF NOT EXISTS ix_lab_culture_order_order_test_id ON lab_culture_order (order_test_id);
CREATE INDEX IF NOT EXISTS ix_lab_culture_order_tenant_id ON lab_culture_order (tenant_id);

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

-- [ЛІС] lab_employee_settings (LabEmployeeSettings)
CREATE TABLE IF NOT EXISTS lab_employee_settings (
    employee_id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    digital_signature_cert_id varchar(128),
    is_active boolean NOT NULL,
    lab_role varchar(32) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    position_name varchar(256),
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_employee_settings PRIMARY KEY (employee_id)
);
CREATE INDEX IF NOT EXISTS ix_lab_employee_settings_tenant_id ON lab_employee_settings (tenant_id);

-- [ЛІС] lab_eucast_breakpoint (LabEucastBreakpoint)
CREATE TABLE IF NOT EXISTS lab_eucast_breakpoint (
    id uuid NOT NULL,
    antibiotic_id integer NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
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
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_method_type PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_method_type_tenant_id ON lab_method_type (tenant_id);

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
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_micro_organism PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_micro_organism_tenant_id ON lab_micro_organism (tenant_id);

-- [ЛІС] lab_numerator (LabNumerator)
CREATE TABLE IF NOT EXISTS lab_numerator (
    tenant_id uuid NOT NULL,
    code uuid NOT NULL,
    mask varchar(64) NOT NULL,
    modified_on timestamp without time zone,
    name varchar(128) NOT NULL,
    reset_by_period boolean NOT NULL,
    CONSTRAINT pk_lab_numerator PRIMARY KEY (tenant_id, code)
);
CREATE INDEX IF NOT EXISTS ix_lab_numerator_tenant_id ON lab_numerator (tenant_id);

-- [ЛІС] lab_order (LabOrder)
CREATE TABLE IF NOT EXISTS lab_order (
    id uuid NOT NULL,
    authorization_number varchar(64),
    cancel_reason varchar(512),
    clinical_notes text,
    completed_at timestamp without time zone,
    created_by uuid NOT NULL,
    created_by_id uuid,
    created_on timestamp without time zone NOT NULL,
    department_id uuid,
    diagnostic_report_id uuid,
    doctor_id uuid,
    ehealth_referral_id uuid,
    icd10_code varchar(16),
    insurance_policy_number varchar(64),
    is_pregnant boolean NOT NULL,
    is_urgent_cito boolean NOT NULL,
    menstrual_phase varchar(32),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_datetime timestamp without time zone NOT NULL,
    order_number varchar(32) NOT NULL,
    paid_amount numeric(18,2) NOT NULL,
    paper_referral_id uuid,
    patient_amount numeric(18,2) NOT NULL,
    patient_id uuid NOT NULL,
    patient_insurance_id uuid,
    payer_amount numeric(18,2) NOT NULL,
    payer_id uuid,
    pregnancy_week integer,
    record_state integer NOT NULL DEFAULT 2,
    referral_type varchar(16) NOT NULL,
    referrer_doctor_name varchar(256),
    referrer_number varchar(64),
    referrer_organization_edrpou varchar(16),
    referrer_organization_name varchar(256),
    released_at timestamp without time zone,
    released_by_id uuid,
    repeat_of_order_id uuid,
    requester_id uuid,
    status varchar(32) NOT NULL,
    tenant_id uuid NOT NULL,
    total_price numeric(18,2) NOT NULL,
    verify_token varchar(128),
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
CREATE INDEX IF NOT EXISTS ix_lab_order_tenant_id_order_datetime ON lab_order (tenant_id, order_datetime);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_order_tenant_id_order_number ON lab_order (tenant_id, order_number);
CREATE INDEX IF NOT EXISTS ix_lab_order_tenant_id_referral_type ON lab_order (tenant_id, referral_type);
CREATE INDEX IF NOT EXISTS ix_lab_order_tenant_id_status ON lab_order (tenant_id, status);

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

-- [ЛІС] lab_order_sample (LabOrderSample)
CREATE TABLE IF NOT EXISTS lab_order_sample (
    id uuid NOT NULL,
    barcode varchar(32) NOT NULL,
    biomaterial_type_id integer NOT NULL,
    collect_checklist_json text,
    collected_at timestamp without time zone,
    collected_by_id uuid,
    container_type varchar(64),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    current_stage varchar(32),
    derivation_index integer NOT NULL,
    derivation_type varchar(16) NOT NULL,
    group_numb integer NOT NULL,
    is_clotted boolean NOT NULL,
    is_hemolyzed boolean NOT NULL,
    is_icteric boolean NOT NULL,
    is_insufficient_volume boolean NOT NULL,
    is_lipemic boolean NOT NULL,
    lab_section_id uuid,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_id uuid NOT NULL,
    parent_sample_id uuid,
    plan_reasons varchar(128),
    received_at timestamp without time zone,
    received_by_id uuid,
    record_state integer NOT NULL DEFAULT 2,
    reject_reason varchar(512),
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

-- [ЛІС] lab_order_test (LabOrderTest)
CREATE TABLE IF NOT EXISTS lab_order_test (
    id uuid NOT NULL,
    assigned_analyzer_id uuid,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    display_order integer NOT NULL,
    is_reflex boolean NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_id uuid NOT NULL,
    performer_id uuid,
    profile_id uuid,
    record_state integer NOT NULL DEFAULT 2,
    reflex_from_test_id uuid,
    reflex_needs_confirmation boolean NOT NULL,
    reject_reason varchar(512),
    released_at timestamp without time zone,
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

-- [ЛІС] lab_panic_call (LabPanicCall)
CREATE TABLE IF NOT EXISTS lab_panic_call (
    id uuid NOT NULL,
    comments varchar(1024),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    department varchar(256),
    doctor_notified_name varchar(256) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    notified_at timestamp without time zone NOT NULL,
    notified_by_id uuid NOT NULL,
    order_id uuid NOT NULL,
    patient_name varchar(256) NOT NULL,
    phone varchar(32) NOT NULL,
    readback_confirmed boolean NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    result_id uuid NOT NULL,
    tenant_id uuid NOT NULL,
    test_code varchar(64) NOT NULL,
    value varchar(64) NOT NULL,
    CONSTRAINT pk_lab_panic_call PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_panic_call_tenant_id ON lab_panic_call (tenant_id);

-- [ЛІС] lab_patient_notification (LabPatientNotification)
CREATE TABLE IF NOT EXISTS lab_patient_notification (
    id uuid NOT NULL,
    channel varchar(16) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_id uuid,
    patient_id uuid NOT NULL,
    payload text NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    sent_at timestamp without time zone,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_patient_notification PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_patient_notification_tenant_id ON lab_patient_notification (tenant_id);

-- [ЛІС] lab_payer (LabPayer)
CREATE TABLE IF NOT EXISTS lab_payer (
    id uuid NOT NULL,
    code varchar(32) NOT NULL,
    contact_person varchar(256),
    contract_date timestamp without time zone,
    contract_number varchar(64),
    contract_valid_to timestamp without time zone,
    coverage_pct numeric(18,2) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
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
    CONSTRAINT pk_lab_payer PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_payer_price_list_id ON lab_payer (price_list_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_payer_tenant_id_code ON lab_payer (tenant_id, code);

-- [ЛІС] lab_payment (LabPayment)
CREATE TABLE IF NOT EXISTS lab_payment (
    id uuid NOT NULL,
    amount numeric(18,2) NOT NULL,
    cashier_id uuid,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    method varchar(16) NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    note varchar(512),
    order_id uuid NOT NULL,
    paid_at timestamp without time zone NOT NULL,
    receipt_number varchar(32) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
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

-- [ЛІС] lab_qc_material (LabQcMaterial)
CREATE TABLE IF NOT EXISTS lab_qc_material (
    id uuid NOT NULL,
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

-- [ЛІС] lab_qc_target (LabQcTarget)
CREATE TABLE IF NOT EXISTS lab_qc_target (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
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
    reagent_name varchar(256) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    test_code varchar(64),
    tests_initial integer NOT NULL,
    tests_remaining integer NOT NULL,
    CONSTRAINT pk_lab_reagent_lot PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_reagent_lot_analyzer_id ON lab_reagent_lot (analyzer_id);
CREATE INDEX IF NOT EXISTS ix_lab_reagent_lot_tenant_id ON lab_reagent_lot (tenant_id);

-- [ЛІС] lab_reference_layer (LabReferenceLayer)
CREATE TABLE IF NOT EXISTS lab_reference_layer (
    id uuid NOT NULL,
    age_from double precision NOT NULL,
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
    tenant_id uuid NOT NULL,
    test_code varchar(64) NOT NULL,
    test_id uuid,
    unit varchar(64),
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
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    numeric_value double precision,
    order_test_id uuid NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    result_id uuid NOT NULL,
    snapshot_json text,
    string_value varchar(512),
    tenant_id uuid NOT NULL,
    version integer NOT NULL,
    CONSTRAINT pk_lab_result_history PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_result_history_tenant_id ON lab_result_history (tenant_id);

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
    registered_at timestamp without time zone NOT NULL,
    registered_by_id uuid,
    sample_id uuid,
    secondary_number varchar(64),
    sequence_value bigint NOT NULL,
    status varchar(16) NOT NULL,
    tenant_id uuid NOT NULL,
    CONSTRAINT pk_lab_section_journal_entry PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_section_journal_entry_lab_section_id ON lab_section_journal_entry (lab_section_id);
CREATE INDEX IF NOT EXISTS ix_lab_section_journal_entry_order_id ON lab_section_journal_entry (order_id);
CREATE INDEX IF NOT EXISTS ix_lab_section_journal_entry_sample_id ON lab_section_journal_entry (sample_id);
CREATE INDEX IF NOT EXISTS ix_lab_section_journal_entry_tenant_id_lab_section_id_registered_at ON lab_section_journal_entry (tenant_id, lab_section_id, registered_at);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_section_journal_entry_tenant_id_order_id_lab_section_id_sample_id ON lab_section_journal_entry (tenant_id, order_id, lab_section_id, sample_id);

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

-- [ЛІС] lab_settings (LabSettings)
CREATE TABLE IF NOT EXISTS lab_settings (
    id uuid NOT NULL,
    barcode_prefix varchar(16),
    cold_chain_max_c double precision NOT NULL,
    cold_chain_min_c double precision NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    director_name varchar(256),
    label_printer_host varchar(128),
    label_printer_name varchar(128),
    label_printer_port integer NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    order_number_mask varchar(64) NOT NULL,
    panic_phone varchar(32),
    record_state integer NOT NULL DEFAULT 2,
    report_footer text,
    report_templates_json text NOT NULL,
    tenant_id uuid NOT NULL,
    working_hours varchar(128),
    CONSTRAINT pk_lab_settings PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_settings_tenant_id ON lab_settings (tenant_id);

-- [ЛІС] lab_susceptibility_result (LabSusceptibilityResult)
CREATE TABLE IF NOT EXISTS lab_susceptibility_result (
    id uuid NOT NULL,
    antibiotic_id integer NOT NULL,
    breakpoint_id uuid,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    interpretation varchar(4) NOT NULL,
    is_intrinsic_resistance boolean NOT NULL,
    isolate_id uuid NOT NULL,
    method varchar(32) NOT NULL,
    mic_value_mg_l double precision,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    overridden_by_id uuid,
    override_reason varchar(512),
    record_state integer NOT NULL DEFAULT 2,
    tenant_id uuid NOT NULL,
    zone_diameter_mm double precision,
    CONSTRAINT pk_lab_susceptibility_result PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_susceptibility_result_antibiotic_id ON lab_susceptibility_result (antibiotic_id);
CREATE INDEX IF NOT EXISTS ix_lab_susceptibility_result_isolate_id ON lab_susceptibility_result (isolate_id);
CREATE INDEX IF NOT EXISTS ix_lab_susceptibility_result_tenant_id ON lab_susceptibility_result (tenant_id);

-- [ЛІС] lab_test_definition (LabTestDefinition)
CREATE TABLE IF NOT EXISTS lab_test_definition (
    id uuid NOT NULL,
    biomaterial_type_id integer NOT NULL,
    category varchar(64) NOT NULL,
    code varchar(64) NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    decimal_places integer NOT NULL,
    delta_check_hours integer NOT NULL,
    delta_check_max_pct double precision,
    dropdown_options_json text,
    formula text,
    is_active boolean NOT NULL,
    is_qc_tracked boolean NOT NULL,
    lab_section_id uuid,
    loinc_code varchar(32),
    max_tests_per_tube integer,
    method_code varchar(64),
    method_id integer,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(256) NOT NULL,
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
    unit varchar(64) NOT NULL,
    CONSTRAINT pk_lab_test_definition PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_test_definition_biomaterial_type_id ON lab_test_definition (biomaterial_type_id);
CREATE INDEX IF NOT EXISTS ix_lab_test_definition_lab_section_id ON lab_test_definition (lab_section_id);
CREATE INDEX IF NOT EXISTS ix_lab_test_definition_method_id ON lab_test_definition (method_id);
CREATE INDEX IF NOT EXISTS ix_lab_test_definition_tube_type_id ON lab_test_definition (tube_type_id);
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
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(512) NOT NULL,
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
    applied_layer_id uuid,
    applied_layer_name varchar(256),
    auto_verify_block_reason varchar(512),
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    crit_high double precision,
    crit_low double precision,
    delta_alert boolean NOT NULL,
    delta_percent double precision,
    entered_at timestamp without time zone NOT NULL,
    entered_by_id uuid,
    external_reference varchar(128),
    flag varchar(16) NOT NULL,
    is_auto_verified boolean NOT NULL,
    measured_at timestamp without time zone,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    norm_high double precision,
    norm_low double precision,
    numeric_value double precision,
    operator_comment varchar(1024),
    order_test_id uuid NOT NULL,
    performer_id uuid,
    previous_at timestamp without time zone,
    previous_value double precision,
    raw_message_id uuid,
    record_state integer NOT NULL DEFAULT 2,
    reference_display varchar(256) NOT NULL,
    report_text text,
    string_value varchar(512),
    tenant_id uuid NOT NULL,
    unit varchar(64),
    verification_comment varchar(1024),
    verified_at timestamp without time zone,
    verified_by_id uuid,
    version integer NOT NULL,
    CONSTRAINT pk_lab_test_result PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_test_result_analyzer_id ON lab_test_result (analyzer_id);
CREATE UNIQUE INDEX IF NOT EXISTS ix_lab_test_result_order_test_id ON lab_test_result (order_test_id);
CREATE INDEX IF NOT EXISTS ix_lab_test_result_tenant_id_entered_at ON lab_test_result (tenant_id, entered_at);
CREATE INDEX IF NOT EXISTS ix_lab_test_result_tenant_id_flag ON lab_test_result (tenant_id, flag);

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
    tenant_id uuid NOT NULL,
    usable_volume_ml double precision,
    volume_ml double precision NOT NULL,
    CONSTRAINT pk_lab_tube_type PRIMARY KEY (id)
);
CREATE INDEX IF NOT EXISTS ix_lab_tube_type_tenant_id ON lab_tube_type (tenant_id);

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
    department_type_id uuid NOT NULL,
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
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    edrpou varchar(16),
    email varchar(128),
    legal_name varchar(256) NOT NULL,
    license_number varchar(128),
    logo_base64 text,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    phone varchar(32),
    record_state integer NOT NULL DEFAULT 2,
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
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    criticality_colors_json text,
    decimal_separator varchar(1),
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    record_state integer NOT NULL DEFAULT 2,
    report_date_format varchar(32),
    report_language varchar(8) NOT NULL,
    status_colors_json text,
    time_zone varchar(64) NOT NULL,
    CONSTRAINT pk_tn_settings PRIMARY KEY (tenant_id)
);
CREATE INDEX IF NOT EXISTS ix_tn_settings_tenant_id ON tn_settings (tenant_id);

-- [ЛІС] tn_tenant (TnTenant)
CREATE TABLE IF NOT EXISTS tn_tenant (
    id uuid NOT NULL,
    created_by uuid NOT NULL,
    created_on timestamp without time zone NOT NULL,
    modified_by uuid NOT NULL,
    modified_on timestamp without time zone,
    name varchar(300) NOT NULL,
    record_state integer NOT NULL DEFAULT 2,
    type varchar(16) NOT NULL,
    CONSTRAINT pk_tn_tenant PRIMARY KEY (id)
);

-- ----------------------------------------------------------------------------- зовнішні ключі
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_id_membership_department_id') THEN ALTER TABLE id_membership ADD CONSTRAINT fk_id_membership_department_id FOREIGN KEY (department_id) REFERENCES tn_division (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_id_membership_tenant_id') THEN ALTER TABLE id_membership ADD CONSTRAINT fk_id_membership_tenant_id FOREIGN KEY (tenant_id) REFERENCES tn_tenant (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_id_membership_user_id') THEN ALTER TABLE id_membership ADD CONSTRAINT fk_id_membership_user_id FOREIGN KEY (user_id) REFERENCES cmn_person (id) ON DELETE CASCADE; END IF; END $$; -- → [MedLink]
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
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_archive_cell_rack_id') THEN ALTER TABLE lab_archive_cell ADD CONSTRAINT fk_lab_archive_cell_rack_id FOREIGN KEY (rack_id) REFERENCES lab_archive_rack (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_archive_cell_sample_id') THEN ALTER TABLE lab_archive_cell ADD CONSTRAINT fk_lab_archive_cell_sample_id FOREIGN KEY (sample_id) REFERENCES lab_order_sample (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_culture_order_order_id') THEN ALTER TABLE lab_culture_order ADD CONSTRAINT fk_lab_culture_order_order_id FOREIGN KEY (order_id) REFERENCES lab_order (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_culture_order_order_test_id') THEN ALTER TABLE lab_culture_order ADD CONSTRAINT fk_lab_culture_order_order_test_id FOREIGN KEY (order_test_id) REFERENCES lab_order_test (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_employee_settings_employee_id') THEN ALTER TABLE lab_employee_settings ADD CONSTRAINT fk_lab_employee_settings_employee_id FOREIGN KEY (employee_id) REFERENCES org_employee (id) ON DELETE CASCADE; END IF; END $$; -- → [MedLink]
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_eucast_breakpoint_antibiotic_id') THEN ALTER TABLE lab_eucast_breakpoint ADD CONSTRAINT fk_lab_eucast_breakpoint_antibiotic_id FOREIGN KEY (antibiotic_id) REFERENCES lab_antibiotic (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_eucast_breakpoint_organism_id') THEN ALTER TABLE lab_eucast_breakpoint ADD CONSTRAINT fk_lab_eucast_breakpoint_organism_id FOREIGN KEY (organism_id) REFERENCES lab_micro_organism (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_invoice_payer_id') THEN ALTER TABLE lab_invoice ADD CONSTRAINT fk_lab_invoice_payer_id FOREIGN KEY (payer_id) REFERENCES lab_payer (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_isolate_culture_order_id') THEN ALTER TABLE lab_isolate ADD CONSTRAINT fk_lab_isolate_culture_order_id FOREIGN KEY (culture_order_id) REFERENCES lab_culture_order (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_isolate_organism_id') THEN ALTER TABLE lab_isolate ADD CONSTRAINT fk_lab_isolate_organism_id FOREIGN KEY (organism_id) REFERENCES lab_micro_organism (id) ON DELETE CASCADE; END IF; END $$;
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
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_payer_price_list_id') THEN ALTER TABLE lab_payer ADD CONSTRAINT fk_lab_payer_price_list_id FOREIGN KEY (price_list_id) REFERENCES lab_price_list (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_payment_order_id') THEN ALTER TABLE lab_payment ADD CONSTRAINT fk_lab_payment_order_id FOREIGN KEY (order_id) REFERENCES lab_order (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_performer_department_id') THEN ALTER TABLE lab_performer ADD CONSTRAINT fk_lab_performer_department_id FOREIGN KEY (department_id) REFERENCES tn_division (id) ON DELETE SET NULL; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_performer_test_performer_id') THEN ALTER TABLE lab_performer_test ADD CONSTRAINT fk_lab_performer_test_performer_id FOREIGN KEY (performer_id) REFERENCES lab_performer (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_performer_test_test_id') THEN ALTER TABLE lab_performer_test ADD CONSTRAINT fk_lab_performer_test_test_id FOREIGN KEY (test_id) REFERENCES lab_test_definition (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_price_list_item_price_list_id') THEN ALTER TABLE lab_price_list_item ADD CONSTRAINT fk_lab_price_list_item_price_list_id FOREIGN KEY (price_list_id) REFERENCES lab_price_list (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_price_package_price_list_id') THEN ALTER TABLE lab_price_package ADD CONSTRAINT fk_lab_price_package_price_list_id FOREIGN KEY (price_list_id) REFERENCES lab_price_list (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_qc_material_analyzer_id') THEN ALTER TABLE lab_qc_material ADD CONSTRAINT fk_lab_qc_material_analyzer_id FOREIGN KEY (analyzer_id) REFERENCES lab_analyzer (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_qc_result_qc_material_id') THEN ALTER TABLE lab_qc_result ADD CONSTRAINT fk_lab_qc_result_qc_material_id FOREIGN KEY (qc_material_id) REFERENCES lab_qc_material (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_qc_target_qc_material_id') THEN ALTER TABLE lab_qc_target ADD CONSTRAINT fk_lab_qc_target_qc_material_id FOREIGN KEY (qc_material_id) REFERENCES lab_qc_material (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_reagent_lot_analyzer_id') THEN ALTER TABLE lab_reagent_lot ADD CONSTRAINT fk_lab_reagent_lot_analyzer_id FOREIGN KEY (analyzer_id) REFERENCES lab_analyzer (id); END IF; END $$;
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
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_susceptibility_result_antibiotic_id') THEN ALTER TABLE lab_susceptibility_result ADD CONSTRAINT fk_lab_susceptibility_result_antibiotic_id FOREIGN KEY (antibiotic_id) REFERENCES lab_antibiotic (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_susceptibility_result_isolate_id') THEN ALTER TABLE lab_susceptibility_result ADD CONSTRAINT fk_lab_susceptibility_result_isolate_id FOREIGN KEY (isolate_id) REFERENCES lab_isolate (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_test_definition_biomaterial_type_id') THEN ALTER TABLE lab_test_definition ADD CONSTRAINT fk_lab_test_definition_biomaterial_type_id FOREIGN KEY (biomaterial_type_id) REFERENCES lab_biomaterial_type (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_test_definition_lab_section_id') THEN ALTER TABLE lab_test_definition ADD CONSTRAINT fk_lab_test_definition_lab_section_id FOREIGN KEY (lab_section_id) REFERENCES lab_section (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_test_definition_method_id') THEN ALTER TABLE lab_test_definition ADD CONSTRAINT fk_lab_test_definition_method_id FOREIGN KEY (method_id) REFERENCES lab_method_type (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_test_definition_tube_type_id') THEN ALTER TABLE lab_test_definition ADD CONSTRAINT fk_lab_test_definition_tube_type_id FOREIGN KEY (tube_type_id) REFERENCES lab_tube_type (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_test_profile_ehealth_service_catalog_service_id') THEN ALTER TABLE lab_test_profile ADD CONSTRAINT fk_lab_test_profile_ehealth_service_catalog_service_id FOREIGN KEY (ehealth_service_catalog_service_id) REFERENCES ehe_service_catalog_service (id); END IF; END $$; -- → [MedLink]
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_test_profile_organization_service_id') THEN ALTER TABLE lab_test_profile ADD CONSTRAINT fk_lab_test_profile_organization_service_id FOREIGN KEY (organization_service_id) REFERENCES org_organization_service (id); END IF; END $$; -- → [MedLink]
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_test_profile_item_profile_id') THEN ALTER TABLE lab_test_profile_item ADD CONSTRAINT fk_lab_test_profile_item_profile_id FOREIGN KEY (profile_id) REFERENCES lab_test_profile (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_test_profile_item_test_id') THEN ALTER TABLE lab_test_profile_item ADD CONSTRAINT fk_lab_test_profile_item_test_id FOREIGN KEY (test_id) REFERENCES lab_test_definition (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_test_result_analyzer_id') THEN ALTER TABLE lab_test_result ADD CONSTRAINT fk_lab_test_result_analyzer_id FOREIGN KEY (analyzer_id) REFERENCES lab_analyzer (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_lab_test_result_order_test_id') THEN ALTER TABLE lab_test_result ADD CONSTRAINT fk_lab_test_result_order_test_id FOREIGN KEY (order_test_id) REFERENCES lab_order_test (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_ord_order_identifier_order_id') THEN ALTER TABLE ord_order_identifier ADD CONSTRAINT fk_ord_order_identifier_order_id FOREIGN KEY (order_id) REFERENCES lab_order (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_ord_order_identifier_tenant_id') THEN ALTER TABLE ord_order_identifier ADD CONSTRAINT fk_ord_order_identifier_tenant_id FOREIGN KEY (tenant_id) REFERENCES tn_tenant (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_ord_patient_tenant_id') THEN ALTER TABLE ord_patient ADD CONSTRAINT fk_ord_patient_tenant_id FOREIGN KEY (tenant_id) REFERENCES tn_tenant (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_ord_patient_identifier_patient_id') THEN ALTER TABLE ord_patient_identifier ADD CONSTRAINT fk_ord_patient_identifier_patient_id FOREIGN KEY (patient_id) REFERENCES ord_patient (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_ord_patient_identifier_tenant_id') THEN ALTER TABLE ord_patient_identifier ADD CONSTRAINT fk_ord_patient_identifier_tenant_id FOREIGN KEY (tenant_id) REFERENCES tn_tenant (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_ord_patient_insurance_patient_card_id') THEN ALTER TABLE ord_patient_insurance ADD CONSTRAINT fk_ord_patient_insurance_patient_card_id FOREIGN KEY (patient_card_id) REFERENCES ord_patient (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_ord_patient_insurance_payer_id') THEN ALTER TABLE ord_patient_insurance ADD CONSTRAINT fk_ord_patient_insurance_payer_id FOREIGN KEY (payer_id) REFERENCES lab_payer (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_ord_patient_insurance_tenant_id') THEN ALTER TABLE ord_patient_insurance ADD CONSTRAINT fk_ord_patient_insurance_tenant_id FOREIGN KEY (tenant_id) REFERENCES tn_tenant (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_ord_requester_tenant_id') THEN ALTER TABLE ord_requester ADD CONSTRAINT fk_ord_requester_tenant_id FOREIGN KEY (tenant_id) REFERENCES tn_tenant (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_tn_division_department_type_id') THEN ALTER TABLE tn_division ADD CONSTRAINT fk_tn_division_department_type_id FOREIGN KEY (department_type_id) REFERENCES cmn_enum_record (id) ON DELETE CASCADE; END IF; END $$; -- → [MedLink]
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_tn_division_tenant_id') THEN ALTER TABLE tn_division ADD CONSTRAINT fk_tn_division_tenant_id FOREIGN KEY (tenant_id) REFERENCES tn_tenant (id); END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_tn_requisites_tenant_id') THEN ALTER TABLE tn_requisites ADD CONSTRAINT fk_tn_requisites_tenant_id FOREIGN KEY (tenant_id) REFERENCES tn_tenant (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_tn_sequence_tenant_id') THEN ALTER TABLE tn_sequence ADD CONSTRAINT fk_tn_sequence_tenant_id FOREIGN KEY (tenant_id) REFERENCES tn_tenant (id) ON DELETE CASCADE; END IF; END $$;
DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_tn_settings_tenant_id') THEN ALTER TABLE tn_settings ADD CONSTRAINT fk_tn_settings_tenant_id FOREIGN KEY (tenant_id) REFERENCES tn_tenant (id) ON DELETE CASCADE; END IF; END $$;

COMMIT;
