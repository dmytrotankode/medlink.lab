#!/usr/bin/env bash
# Idempotent: binds a test identity user (sub from id-test) to the 16 demo role profiles of the /lab-v2 stand.
# For each of the 16 demo employees it creates a clone (person with cmn_person.user_id = <sub> + employee + membership +
# lab settings + the same security profile): id_membership allows one employee per person per tenant, so 16 profiles need
# 16 persons. Then after the identity login try-authenticate returns 16 rows and the SPA shows the profile picker.
# Existing demo data is not changed. Re-run with another sub to rebind.
# Usage:  tools/deploy/lab-v2-link-identity-demo.sh <identity-user-id(sub)>   (from the dev PC, over ssh)
# Remove: tools/deploy/lab-v2-link-identity-demo.sh --remove
set -euo pipefail
SUB="${1:?identity user id (sub) or --remove}"
SSH="ssh -i $HOME/.ssh/medone_ed25519 -o BatchMode=yes root@94.130.180.117"
IDS=(01 02 03 04 05 06 0d 0e 0f 10 11 12 13 14 15 16)
SRC=""; SRCU=""
for n in "${IDS[@]}"; do
  SRC+="'0e000000-0000-0000-0000-0000000000$n',"; SRCU+="'0e000000-0000-0000-0000-0000000000$n'::uuid,"
done
SRC="${SRC%,}"; SRCU="${SRCU%,}"
CLEAN="
delete from sys_user_profile where user_id like '0e000000-0000-0000-0001-%';
delete from lab_employee_settings where employee_id like '0e000000-0000-0000-0001-%';
delete from org_employee where id like '0e000000-0000-0000-0001-%';
delete from id_membership where id::text like '0e000000-0000-0000-0001-%';"
if [ "$SUB" = "--remove" ]; then
SQL="begin; $CLEAN
delete from cmn_person where id like '0e000000-0000-0000-0002-%' or id='a0000000-0000-4000-8000-0000000000d1';
commit;"
else
[[ "$SUB" =~ ^[0-9a-fA-F-]{36}$ ]] || { echo "bad sub"; exit 1; }
SQL="
begin;
create temp table te as select * from org_employee where id in ($SRC);
create temp table tm as select * from id_membership where id in ($SRCU);
create temp table tl as select * from lab_employee_settings where employee_id in ($SRC);
create temp table tu as select * from sys_user_profile where user_id in ($SRC) and record_state=2;
create temp table tp as select p.*, e.id as src_emp from cmn_person p join org_employee e on e.person_id=p.id where e.id in ($SRC);
update tp set id='0e000000-0000-0000-0002-'||right(src_emp,12), last_name='Test_owner1', name=(select l.lab_role[1] from tl l where l.employee_id=tp.src_emp), middle_name='', phone=null, email=null, user_id='$SUB', created_on=now();
update tp set caption=last_name||' · '||name;
update te set person_id='0e000000-0000-0000-0002-'||right(id,12), caption='Test_owner1 · '||(select l.lab_role[1] from tl l where l.employee_id=te.id);
update te set id='0e000000-0000-0000-0001-'||right(id,12), created_on=now();
update tm set id=('0e000000-0000-0000-0001-'||right(id::text,12))::uuid, user_id=('0e000000-0000-0000-0002-'||right(id::text,12))::uuid, created_on=now();
update tl set employee_id='0e000000-0000-0000-0001-'||right(employee_id,12), digital_signature_cert_id=null, created_on=now();
update tu set id=md5('lab-v2-demo-link'||user_id||profile_id)::uuid::text, user_id='0e000000-0000-0000-0001-'||right(user_id,12), created_on=now();
alter table tp drop column src_emp;
insert into cmn_person select * from tp on conflict (id) do update set user_id=excluded.user_id, record_state=2;
insert into id_membership select * from tm on conflict (id) do update set user_id=excluded.user_id;
insert into org_employee (id,caption,person_id,tenant_id,department_id,department_section_id,position_type_id,working_start_date,has_schedule_with_partner,created_on,created_by,modified_on,modified_by,record_state) select id,caption,person_id,tenant_id,department_id,department_section_id,position_type_id,working_start_date,has_schedule_with_partner,created_on,created_by,modified_on,modified_by,record_state from te on conflict (id) do update set person_id=excluded.person_id, caption=excluded.caption;
-- is_active=false: clones are not listed on the stand login page and in employee dropdowns, rights come from the security profile
update tl set is_active=false;
insert into lab_employee_settings select * from tl on conflict (employee_id) do update set is_active=false;
insert into sys_user_profile select * from tu on conflict (id) do nothing;
commit;
select count(*) persons from cmn_person where user_id='$SUB';
select e.caption, (select count(*) from sys_user_profile where user_id=e.id) profiles from org_employee e where e.id like '0e000000-0000-0000-0001-%' order by e.id;"
fi
echo "$SQL" | $SSH "docker exec -i medlink-lab-v2-pg psql -U postgres -d lis_v3 -v ON_ERROR_STOP=1"
