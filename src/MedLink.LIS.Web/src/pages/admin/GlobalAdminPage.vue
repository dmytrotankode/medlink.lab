<template>
  <div class="global-admin-page" data-testid="globalAdminPage">
    <page-header :title="$t('GlobalAdmin.Page.Title')" icon="fas fa-hospital" :subtitle="$t('GlobalAdmin.Page.Subtitle')" :breadcrumbs="[{ label: $t('GlobalAdmin.Breadcrumb.Administration') }, { label: $t('GlobalAdmin.Breadcrumb.Organizations') }]" />
    <q-banner v-if="error" dense rounded class="bg-red-1 text-negative q-mb-sm">{{ error }}</q-banner>

    <q-table
      :data="organizations"
      :columns="organizationColumns"
      row-key="id"
      dense
      flat
      bordered
      :loading="loading"
      :pagination="{ rowsPerPage: 20 }"
      :no-data-label="$t('GlobalAdmin.Organizations.Empty')"
      data-testid="globalAdminOrganizations"
      @row-click="selectOrganization"
    >
      <template v-slot:body-cell-caption="props">
        <q-td :props="props">
          <div class="row items-center no-wrap q-gutter-xs">
            <q-icon v-if="props.row.inMis === false" name="warning" color="orange-9" data-testid="globalAdminOrganizationMissingIcon" />
            <span>{{ props.row.caption }}</span>
            <q-badge v-if="props.row.archived" color="grey-7" :label="$t('GlobalAdmin.Organization.ArchivedBadge')" data-testid="globalAdminOrganizationArchived" />
          </div>
          <div v-if="props.row.inMis === false" class="text-caption text-orange-10" data-testid="globalAdminOrganizationMissingReason">{{ props.row.missingReason }}</div>
        </q-td>
      </template>
    </q-table>

    <div v-if="selectedId" class="q-mt-md">
      <div class="row q-col-gutter-sm items-end q-mb-md">
        <q-input dense outlined class="col" v-model="misBaseUrl" :label="$t('GlobalAdmin.Mis.AddressLabel')" data-testid="globalAdminMisAddress" />
        <div class="col-auto">
          <q-btn color="primary" :label="$t('GlobalAdmin.Mis.SaveAddress')" :loading="savingMis" data-testid="globalAdminSaveMis" @click="saveMisAddress" />
        </div>
      </div>

      <q-banner v-if="misAddressNotice" dense rounded class="bg-orange-1 text-orange-10 q-mb-sm" data-testid="globalAdminMisAddressNotice">{{ misAddressNotice }}</q-banner>

      <q-banner v-if="!packageInMis && !archivedSelected" dense rounded class="bg-orange-1 text-orange-10 q-mb-sm" data-testid="globalAdminOrganizationMissingNotice">
        <div class="row items-center justify-between no-wrap">
          <span>{{ $t('GlobalAdmin.Organization.MissingInMis') }}</span>
          <q-btn dense flat color="negative" :label="$t('GlobalAdmin.Organization.Archive')" :loading="archiving" data-testid="globalAdminArchive" @click="archiveSelected" />
        </div>
      </q-banner>

      <div v-if="organizationPackage" class="q-mb-md" data-testid="globalAdminPackage">
        <div class="text-subtitle1 q-mb-sm">{{ organizationPackage.caption || organizationPackage.fullName }}</div>
        <div v-if="organizationPackage.ehealthOrganization" class="text-caption q-mb-sm" data-testid="globalAdminEhealthCard">
          <div>{{ $t('GlobalAdmin.Card.Edrpou', { value: organizationPackage.ehealthOrganization.edrpou || '—' }) }}</div>
          <div>{{ $t('GlobalAdmin.Card.EhealthId', { value: organizationPackage.ehealthOrganization.ehealthId || '—' }) }}</div>
          <div>{{ $t('GlobalAdmin.Card.ClientId', { value: organizationPackage.ehealthOrganization.securityClientId || '—' }) }}</div>
          <div>{{ $t('GlobalAdmin.Card.Status', { value: organizationPackage.ehealthOrganization.status }) }}</div>
        </div>
        <div v-if="organizationPackage.owner" class="text-caption q-mb-sm" data-testid="globalAdminOwner">
          {{ $t('GlobalAdmin.Card.Owner', { name: ownerName(organizationPackage.owner) }) }}
        </div>
        <div class="row q-col-gutter-sm items-center q-mb-sm">
          <q-btn
            v-if="!organizationPackage.existsInLaboratory"
            color="primary"
            :label="$t('GlobalAdmin.Organization.Create')"
            :loading="creatingOrganization"
            data-testid="globalAdminCreateOrganization"
            @click="openOwnerForm"
          />
          <q-btn
            v-else
            color="primary"
            outline
            :label="$t('GlobalAdmin.Organization.Resync')"
            :loading="creatingOrganization"
            data-testid="globalAdminResyncOrganization"
            @click="resyncOrganization"
          />
          <span v-if="organizationPackage.existsInLaboratory" class="text-caption text-positive" data-testid="globalAdminOrganizationExists">{{ $t('GlobalAdmin.Organization.Exists') }}</span>
          <span class="text-caption">{{ $t('GlobalAdmin.Organization.EmployeeCount', { count: organizationPackage.employeeCount }) }}</span>
        </div>

        <q-card v-if="ownerFormOpen" flat bordered class="q-mb-md" data-testid="globalAdminOwnerForm">
          <q-card-section>
            <div class="text-subtitle2 q-mb-xs">{{ $t('GlobalAdmin.OwnerForm.Title') }}</div>
            <div class="text-caption q-mb-sm">{{ $t('GlobalAdmin.OwnerForm.Hint') }}</div>
            <div class="row q-col-gutter-sm">
              <q-input dense outlined class="col-12 col-sm-4" v-model="ownerDraft.identityLogin" :label="$t('GlobalAdmin.OwnerForm.Login')" autocomplete="off" data-testid="globalAdminOwnerLogin" />
              <q-input dense outlined class="col-12 col-sm-4" v-model="ownerDraft.identityPassword" :label="$t('GlobalAdmin.OwnerForm.Password')" type="password" autocomplete="new-password" data-testid="globalAdminOwnerPassword" />
              <q-select dense outlined class="col-12 col-sm-4" emit-value map-options :options="roles" v-model="ownerDraft.labRole" :label="$t('GlobalAdmin.OwnerForm.Role')" data-testid="globalAdminOwnerRole" />
            </div>
          </q-card-section>
          <q-card-actions align="right">
            <q-btn flat :label="$t('GlobalAdmin.Common.Cancel')" @click="ownerFormOpen = false" />
            <q-btn color="primary" :label="$t('GlobalAdmin.OwnerForm.Submit')" :loading="creatingOrganization" data-testid="globalAdminOwnerSubmit" @click="createSelected" />
          </q-card-actions>
        </q-card>

        <q-banner v-if="ownerNote" dense rounded class="bg-orange-1 text-orange-10 q-mb-sm" data-testid="globalAdminOwnerNote">{{ ownerNote }}</q-banner>

        <div class="text-subtitle2 q-mb-xs">{{ $t('GlobalAdmin.Departments.Title') }}</div>
        <q-table :data="organizationPackage.departments" :columns="departmentColumns" row-key="id" dense flat bordered :pagination="{ rowsPerPage: 10 }" :no-data-label="$t('GlobalAdmin.Departments.Empty')" data-testid="globalAdminDepartments" />

        <div class="text-subtitle2 q-mb-xs q-mt-sm">{{ $t('GlobalAdmin.Divisions.Title') }}</div>
        <q-table :data="organizationPackage.divisions" :columns="divisionColumns" row-key="id" dense flat bordered :pagination="{ rowsPerPage: 10 }" :no-data-label="$t('GlobalAdmin.Divisions.Empty')" data-testid="globalAdminDivisions">
          <template v-slot:body-cell-kind="props">
            <q-td :props="props">{{ divisionKind(props.row.kind) }}</q-td>
          </template>
        </q-table>
      </div>

      <div class="text-subtitle2 q-mb-sm">{{ $t('GlobalAdmin.Employees.Title') }}</div>
      <q-table
        :data="employees"
        :columns="employeeColumns"
        row-key="id"
        dense
        flat
        bordered
        wrap-cells
        :loading="loadingEmployees"
        :pagination="{ rowsPerPage: 20 }"
        :no-data-label="$t('GlobalAdmin.Employees.Empty')"
        data-testid="globalAdminEmployees"
      >
        <template v-slot:body-cell-name="props">
          <q-td :props="props">
            <span>{{ props.row.name }}</span>
            <q-badge v-if="props.row.isOwner" color="primary" :label="$t('GlobalAdmin.Employee.OwnerBadge')" class="q-ml-xs" />
            <div v-if="props.row.labRoles && props.row.labRoles.length" class="text-caption global-admin-wrap-cell" data-testid="globalAdminEmployeeRoles">{{ props.row.labRoles.join(', ') }}</div>
            <div v-if="misRoleNames(props.row).length" class="text-caption global-admin-wrap-cell" data-testid="globalAdminEmployeeMisRoles">{{ $t('GlobalAdmin.Employee.MisRoles', { roles: misRoleNames(props.row).join(', ') }) }}</div>
            <div v-if="props.row.mainSpeciality" class="text-caption global-admin-wrap-cell" data-testid="globalAdminEmployeeSpeciality">{{ $t('GlobalAdmin.Employee.Speciality', { name: props.row.mainSpeciality }) }}</div>
          </q-td>
        </template>
        <template v-slot:body-cell-employeeTypeCode="props">
          <q-td :props="props">
            <span v-if="props.row.employeeTypeCode">{{ props.row.employeeTypeCode }}</span>
            <span v-else class="text-grey-6" data-testid="globalAdminEmployeeTypeEmpty">—</span>
          </q-td>
        </template>
        <template v-slot:body-cell-speciality="props">
          <q-td :props="props">
            <div v-if="props.row.specialities && props.row.specialities.length" data-testid="globalAdminEmployeeSpecialityList">
              <div v-for="item in props.row.specialities" :key="item.id" class="row items-center q-gutter-xs global-admin-wrap-cell">
                <span>{{ item.caption }}</span>
                <q-badge v-if="item.isMain" color="primary" :label="$t('GlobalAdmin.Employee.MainSpecialityBadge')" data-testid="globalAdminEmployeeMainSpeciality" />
              </div>
            </div>
            <span v-else-if="props.row.mainSpeciality">{{ props.row.mainSpeciality }}</span>
            <span v-else class="text-grey-6" data-testid="globalAdminEmployeeSpecialityEmpty">—</span>
          </q-td>
        </template>
        <template v-slot:body-cell-role="props">
          <q-td :props="props">
            <span v-if="props.row.labRoles && props.row.labRoles.length" class="text-caption global-admin-wrap-cell" data-testid="globalAdminEmployeeLabRole">{{ $t('GlobalAdmin.Employee.LabRole', { roles: props.row.labRoles.join(', ') }) }}</span>
            <q-select v-else dense outlined emit-value map-options :options="roles" v-model="drafts[props.row.id].labRole" :label="$t('GlobalAdmin.Employee.LabRoleLabel')" />
          </q-td>
        </template>
        <template v-slot:body-cell-account="props">
          <q-td :props="props">
            <span v-if="props.row.login" class="text-caption" data-testid="globalAdminEmployeeLogin">{{ props.row.login }}</span>
            <div v-else-if="!props.row.hasAccount" class="row q-col-gutter-sm">
              <q-input dense outlined class="col" v-model="drafts[props.row.id].identityLogin" :label="$t('GlobalAdmin.Employee.LoginLabel')" autocomplete="off" />
              <q-input dense outlined class="col" v-model="drafts[props.row.id].identityPassword" :label="$t('GlobalAdmin.Employee.PasswordLabel')" type="password" autocomplete="new-password" />
            </div>
            <span v-else class="text-caption">{{ $t('GlobalAdmin.Employee.AccountExists') }}</span>
          </q-td>
        </template>
        <template v-slot:body-cell-actions="props">
          <q-td :props="props">
            <q-btn v-if="!props.row.labRoles || !props.row.labRoles.length" dense color="primary" :label="$t('GlobalAdmin.Employee.AssignRole')" :loading="creatingEmployeeId === props.row.id" @click="createEmployee(props.row)" />
          </q-td>
        </template>
      </q-table>
    </div>
  </div>
</template>

<script>
import { ROLE } from '../../utils/statuses';
import { describeApiError } from '../../services/http';
import { listOrganizations, getOrganizationPackage, createOrganization, archiveOrganization, listEmployees, createEmployee, saveOrganizationMis } from '../../services/globalAdminApiService';

export default {
  name: 'GlobalAdminPage',
  data () {
    return {
      organizations: [],
      employees: [],
      drafts: {},
      loading: false,
      loadingEmployees: false,
      savingMis: false,
      archiving: false,
      creatingOrganization: false,
      creatingEmployeeId: null,
      selectedId: null,
      packageInMis: true,
      archivedSelected: false,
      organizationPackage: null,
      ownerFormOpen: false,
      ownerNote: '',
      ownerDraft: { identityLogin: '', identityPassword: '', labRole: null },
      misAddressNotice: '',
      misBaseUrl: '',
      error: '',
      organizationColumns: [
        { name: 'caption', label: this.$t('GlobalAdmin.Column.Name'), field: 'caption', align: 'left' },
        { name: 'edrpou', label: this.$t('GlobalAdmin.Column.Edrpou'), field: 'edrpou', align: 'left' },
        { name: 'ehealthId', label: this.$t('GlobalAdmin.Column.EhealthId'), field: 'ehealthId', align: 'left' },
        { name: 'misBaseUrl', label: this.$t('GlobalAdmin.Column.MisAddress'), field: 'misBaseUrl', align: 'left' }
      ],
      departmentColumns: [
        { name: 'caption', label: this.$t('GlobalAdmin.Column.Department'), field: 'caption', align: 'left' },
        { name: 'code', label: this.$t('GlobalAdmin.Column.Code'), field: 'code', align: 'left' },
        { name: 'departmentType', label: this.$t('GlobalAdmin.Column.Type'), field: 'departmentType', align: 'left' }
      ],
      divisionColumns: [
        { name: 'caption', label: this.$t('GlobalAdmin.Column.Name'), field: 'caption', align: 'left' },
        { name: 'kind', label: this.$t('GlobalAdmin.Column.Kind'), field: 'kind', align: 'left' },
        { name: 'ehealthId', label: this.$t('GlobalAdmin.Column.EhealthId'), field: 'ehealthId', align: 'left' }
      ],
      employeeColumns: [
        { name: 'name', label: this.$t('GlobalAdmin.Column.FullName'), field: 'name', align: 'left' },
        { name: 'department', label: this.$t('GlobalAdmin.Column.Department'), field: 'department', align: 'left' },
        { name: 'employeeTypeCode', label: this.$t('GlobalAdmin.Column.EmployeeType'), field: 'employeeTypeCode', align: 'left' },
        { name: 'speciality', label: this.$t('GlobalAdmin.Column.Speciality'), field: 'mainSpeciality', align: 'left' },
        { name: 'role', label: this.$t('GlobalAdmin.Column.Role'), field: 'id', align: 'left' },
        { name: 'account', label: this.$t('GlobalAdmin.Column.Account'), field: 'id', align: 'left' },
        { name: 'actions', label: '', field: 'id', align: 'right' }
      ]
    };
  },
  computed: {
    roles () {
      return Object.keys(ROLE).map(value => ({ value, label: ROLE[value] }));
    },
    addressSavedNotice () {
      return this.$t('GlobalAdmin.Notice.AddressSaved');
    },
    defaultAddressNotice () {
      return this.$t('GlobalAdmin.Notice.DefaultAddress');
    },
    archivedNotice () {
      return this.$t('GlobalAdmin.Notice.Archived');
    }
  },
  created () {
    this.loadOrganizations();
  },
  methods: {
    ownerName (owner) {
      const name = ((owner.lastName || '') + ' ' + (owner.firstName || '')).trim();
      return owner.caption || name || '—';
    },
    misRoleNames (row) {
      if (row.misRoles && row.misRoles.length) return row.misRoles.map(role => role.caption || role.code);
      return row.misRoleCaptions || [];
    },
    async loadOrganizations () {
      this.loading = true;
      this.error = '';
      try {
        const payload = await listOrganizations();
        this.organizations = payload && Array.isArray(payload.organizations) ? payload.organizations : [];
      } catch (error) {
        this.error = describeApiError(error).message;
      } finally {
        this.loading = false;
      }
    },
    divisionKind (kind) {
      if (kind === 'EhealthLicensedUnit') return this.$t('GlobalAdmin.Division.Kind.LicensedUnit');
      if (kind === 'EhealthDivision') return this.$t('GlobalAdmin.Division.Kind.Division');
      return kind || '—';
    },
    openOwnerForm () {
      this.ownerDraft = { identityLogin: '', identityPassword: '', labRole: null };
      this.ownerNote = '';
      this.ownerFormOpen = true;
    },
    async selectOrganization (event, row) {
      this.selectedId = row.id;
      this.misBaseUrl = row.misBaseUrl || '';
      this.organizationPackage = null;
      this.employees = [];
      this.drafts = {};
      this.packageInMis = row.inMis !== false;
      this.archivedSelected = row.archived === true;
      this.misAddressNotice = '';
      this.ownerFormOpen = false;
      this.ownerNote = '';
      if (row.archived) {
        this.misAddressNotice = this.archivedNotice;
        return;
      }
      await this.loadPackage(row.id);
      if (this.organizationPackage && this.organizationPackage.misBaseUrl) this.misBaseUrl = this.organizationPackage.misBaseUrl;
      if (!row.misBaseUrl) this.misAddressNotice = this.defaultAddressNotice;
      this.loadEmployees(row.id);
    },
    async loadPackage (organizationId) {
      this.error = '';
      try {
        this.organizationPackage = await getOrganizationPackage(organizationId);
      } catch (error) {
        this.organizationPackage = null;
        this.error = describeApiError(error).message;
      }
    },
    async saveMisAddress () {
      if (!this.selectedId) return;
      this.savingMis = true;
      this.error = '';
      try {
        const saved = await saveOrganizationMis(this.selectedId, this.misBaseUrl);
        this.misBaseUrl = saved.misBaseUrl || '';
        const row = this.organizations.find(item => item.id === this.selectedId);
        if (row) row.misBaseUrl = this.misBaseUrl;
        this.misAddressNotice = this.addressSavedNotice;
        if (row) await this.loadPackage(row.id);
      } catch (error) {
        this.error = describeApiError(error).message;
      } finally {
        this.savingMis = false;
      }
    },
    async resyncOrganization () {
      if (!this.selectedId) return;
      this.creatingOrganization = true;
      this.error = '';
      this.ownerNote = '';
      try {
        const created = await createOrganization(this.selectedId, { organizationId: this.selectedId });
        this.ownerNote = created && created.ownerNote ? created.ownerNote : this.$t('GlobalAdmin.Notice.Updated');
        await this.loadOrganizations();
        await this.loadPackage(this.selectedId);
        this.loadEmployees(this.selectedId);
      } catch (error) {
        this.error = describeApiError(error).message;
      } finally {
        this.creatingOrganization = false;
      }
    },
    async createSelected () {
      if (!this.selectedId) return;
      this.creatingOrganization = true;
      this.error = '';
      this.ownerNote = '';
      try {
        const body = { organizationId: this.selectedId };
        if (this.ownerDraft.identityLogin || this.ownerDraft.labRole) {
          body.ownerIdentityLogin = this.ownerDraft.identityLogin || null;
          body.ownerIdentityPassword = this.ownerDraft.identityPassword || null;
          body.ownerLabRole = this.ownerDraft.labRole || null;
        }
        const created = await createOrganization(this.selectedId, body);
        this.ownerNote = created && created.ownerNote ? created.ownerNote : '';
        this.ownerFormOpen = false;
        this.ownerDraft = { identityLogin: '', identityPassword: '', labRole: null };
        await this.loadOrganizations();
        await this.loadPackage(this.selectedId);
        this.loadEmployees(this.selectedId);
      } catch (error) {
        this.error = describeApiError(error).message;
      } finally {
        this.creatingOrganization = false;
      }
    },
    async archiveSelected () {
      if (!this.selectedId) return;
      this.archiving = true;
      this.error = '';
      try {
        await archiveOrganization(this.selectedId);
        this.selectedId = null;
        this.organizationPackage = null;
        this.employees = [];
        this.archivedSelected = false;
        await this.loadOrganizations();
      } catch (error) {
        this.error = describeApiError(error).message;
      } finally {
        this.archiving = false;
      }
    },
    async loadEmployees (organizationId) {
      const id = organizationId || this.selectedId;
      if (!id) return;
      if (this.organizationPackage && this.organizationPackage.existsInLaboratory === false) {
        this.employees = [];
        this.drafts = {};
        return;
      }
      this.loadingEmployees = true;
      try {
        const rows = await listEmployees(id);
        const drafts = {};
        rows.forEach(row => {
          drafts[row.id] = { labRole: null, identityLogin: '', identityPassword: '' };
        });
        this.drafts = drafts;
        this.employees = rows;
      } catch (error) {
        this.error = describeApiError(error).message;
      } finally {
        this.loadingEmployees = false;
      }
    },
    async createEmployee (row) {
      const draft = this.drafts[row.id] || {};
      this.creatingEmployeeId = row.id;
      this.error = '';
      const body = { employeeId: row.id, labRole: draft.labRole };
      if (row.userIdIsEmpty) {
        body.identityLogin = draft.identityLogin;
        body.identityPassword = draft.identityPassword;
      }
      try {
        await createEmployee(this.selectedId, body);
        await this.loadEmployees(this.selectedId);
      } catch (error) {
        this.error = describeApiError(error).message;
      } finally {
        this.creatingEmployeeId = null;
      }
    }
  }
};
</script>

<style scoped>
.global-admin-wrap-cell {
  white-space: normal;
  overflow-wrap: anywhere;
}
</style>
