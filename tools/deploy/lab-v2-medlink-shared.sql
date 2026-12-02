-- Стенд /lab-v2: дані MedLink (evomis) у спільній базі ЛІС, «як ніби внесені в MedLink». Ідемпотентно, повторний запуск нічого не дублює.
-- Потрібно для Lab__MedLink__Enabled=true (спільна база) і Ehealth__Mode=MedLinkQueue.
--  1. Профілі безпеки MedLink (sys_profile) з назвами, як у DbInit evomis.
--  2. Працівникам лабораторії призначено профіль MedLink за їхньою роллю (sys_user_profile), як це робить відділ кадрів у MedLink.
--     При вході ЛІС зіставляє профіль із роллю (Lab:MedLink:ProfileRoles) — ланцюжок identity sub → cmn_person.user_id → org_employee → sys_user_profile.
--  3. Організація ЄСОЗ (ehd_organization) з ідентифікатором юрособи з налаштувань організації, якщо її ще немає.
--  4. Події ЛІС→МІС, зняті під час очищення демо-даних («снято: демо-очистка»), переносяться в архів і не показуються як помилки.
-- Типи ключів (uuid або рядок) у різних збірках бази відрізняються, тому записи вставляються через jsonb_populate_record.
begin;

-- 1. Профілі MedLink.
insert into sys_profile
select r.* from (values
    ('Адміністратор своєї організації'),
    ('Головний лікар (eHealth вторинки)'),
    ('Спеціаліст eHealth вторинки'),
    ('Медичний координатор eHealth вторинки'),
    ('Мед адмін eHealth'),
    ('Асистент eHealth вторинки'),
    ('Працівник реєстратури (eHealth вторинки)')
) v(caption)
cross join lateral jsonb_populate_record(null::sys_profile, jsonb_build_object(
    'id', md5('evomis-profile:' || v.caption)::uuid, 'caption', v.caption, 'is_active', true, 'record_state', 2,
    'created_on', now(), 'created_by', '00000000-0000-0000-0000-000000000000', 'modified_on', now(), 'modified_by', '00000000-0000-0000-0000-000000000000')) r
where not exists (select 1 from sys_profile p where p.caption = v.caption);

-- 2. Профіль MedLink кожному активному працівнику лабораторії за першою роллю.
with role_profile(lab_role, caption) as (values
    ('LAB_ADMIN', 'Адміністратор своєї організації'),
    ('LAB_HEAD', 'Головний лікар (eHealth вторинки)'),
    ('LAB_DOCTOR', 'Спеціаліст eHealth вторинки'),
    ('PATHOLOGIST', 'Спеціаліст eHealth вторинки'),
    ('BACTERIOLOGIST', 'Спеціаліст eHealth вторинки'),
    ('QUALITY_MANAGER', 'Медичний координатор eHealth вторинки'),
    ('SENIOR_NURSE', 'Мед адмін eHealth'),
    ('PHLEBOTOMIST', 'Асистент eHealth вторинки'),
    ('REGISTRAR', 'Працівник реєстратури (eHealth вторинки)'),
    ('PATHOLOGY_REGISTRAR', 'Працівник реєстратури (eHealth вторинки)')
), wanted as (
    select s.employee_id::text as employee_id, p.id::text as profile_id
    from lab_employee_settings s
    join org_employee e on e.id::text = s.employee_id::text and e.record_state = 2
    join role_profile rp on rp.lab_role = s.lab_role[1]
    join sys_profile p on p.caption = rp.caption and p.record_state = 2
    where s.is_active
)
insert into sys_user_profile
select r.* from wanted w
cross join lateral jsonb_populate_record(null::sys_user_profile, jsonb_build_object(
    'id', md5('evomis-user-profile:' || w.employee_id || ':' || w.profile_id)::uuid, 'user_id', w.employee_id, 'profile_id', w.profile_id, 'record_state', 2,
    'created_on', now(), 'created_by', '00000000-0000-0000-0000-000000000000', 'modified_on', now(), 'modified_by', '00000000-0000-0000-0000-000000000000')) r
where not exists (select 1 from sys_user_profile u where u.user_id::text = w.employee_id and u.profile_id::text = w.profile_id);

-- 3. Юрособа ЄСОЗ організації (ehd_organization) з налаштувань, якщо в MedLink її ще не внесено.
insert into ehd_person
select r.* from tn_settings s
join tn_tenant t on t.id::text = s.tenant_id::text
cross join lateral jsonb_populate_record(null::ehd_person, jsonb_build_object(
    'id', md5('ehd-owner:' || s.tenant_id::text)::uuid, 'caption', 'Керівник закладу', 'organization_id', s.tenant_id, 'person_request_status', 0,
    'email_verified', false, 'record_state', 2, 'created_on', now(), 'created_by', '00000000-0000-0000-0000-000000000000',
    'modified_on', now(), 'modified_by', '00000000-0000-0000-0000-000000000000')) r
where s.ehealth_legal_entity_id is not null
  and not exists (select 1 from ehd_organization o where o.organization_id::text = s.tenant_id::text and o.ehealth_id is not null and o.record_state = 2)
  and not exists (select 1 from ehd_person p where p.id::text = md5('ehd-owner:' || s.tenant_id::text)::uuid::text);

insert into ehd_organization
select r.* from tn_settings s
join tn_tenant t on t.id::text = s.tenant_id::text
cross join lateral jsonb_populate_record(null::ehd_organization, jsonb_build_object(
    'id', md5('ehd-organization:' || s.tenant_id::text)::uuid, 'caption', t.name, 'organization_id', s.tenant_id, 'owner_id', md5('ehd-owner:' || s.tenant_id::text)::uuid,
    'ehealth_id', s.ehealth_legal_entity_id, 'status', 1, 'is_updated_data_in_ehealth', false, 'no_tax_id', false, 'public_offer_consent', false,
    'record_state', 2, 'created_on', now(), 'created_by', '00000000-0000-0000-0000-000000000000', 'modified_on', now(), 'modified_by', '00000000-0000-0000-0000-000000000000')) r
where s.ehealth_legal_entity_id is not null
  and not exists (select 1 from ehd_organization o where o.organization_id::text = s.tenant_id::text and o.ehealth_id is not null and o.record_state = 2);

-- 4. Події, зняті під час очищення демо-даних: record_state=4 (видалено, як в evomis).
update lab_mis_event_log set record_state = 4, modified_on = now()
where status = 'FAILED' and last_error like 'снято: демо-очистка%' and record_state = 2;

commit;

select (select count(*) from sys_profile where caption in ('Головний лікар (eHealth вторинки)', 'Спеціаліст eHealth вторинки')) as medlink_profiles,
       (select count(*) from sys_user_profile u join sys_profile p on p.id::text = u.profile_id::text where p.caption like '%eHealth%' or p.caption = 'Адміністратор своєї організації') as medlink_links,
       (select count(*) from ehd_organization where ehealth_id is not null and record_state = 2) as ehd_organizations,
       (select count(*) from lab_mis_event_log where record_state = 4 and last_error like 'снято: демо-очистка%') as archived_events;
