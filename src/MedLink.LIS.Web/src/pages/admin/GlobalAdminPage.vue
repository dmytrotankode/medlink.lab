<template>
  <div class="global-admin-page" data-testid="globalAdminPage">
    <page-header title="Організації та співробітники" icon="fas fa-hospital" subtitle="Виберіть організацію, щоб переглянути її дані з МІС" :breadcrumbs="[{ label: 'Адміністрування' }, { label: 'Організації' }]" />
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
      no-data-label="Активних організацій немає"
      data-testid="globalAdminOrganizations"
      @row-click="selectOrganization"
    >
      <template v-slot:body-cell-caption="props">
        <q-td :props="props">
          <div class="row items-center no-wrap q-gutter-xs">
            <q-icon v-if="props.row.inMis === false" name="warning" color="orange-9" data-testid="globalAdminOrganizationMissingIcon" />
            <span>{{ props.row.caption }}</span>
            <q-badge v-if="props.row.archived" color="grey-7" label="Архівовано" data-testid="globalAdminOrganizationArchived" />
          </div>
          <div v-if="props.row.inMis === false" class="text-caption text-orange-10" data-testid="globalAdminOrganizationMissingReason">{{ props.row.missingReason }}</div>
        </q-td>
      </template>
    </q-table>

    <div v-if="selectedId" class="q-mt-md">
      <div class="row q-col-gutter-sm items-end q-mb-md">
        <q-input dense outlined class="col" v-model="misBaseUrl" label="Адреса МІС" data-testid="globalAdminMisAddress" />
        <div class="col-auto">
          <q-btn color="primary" label="Зберегти адресу МІС" :loading="savingMis" data-testid="globalAdminSaveMis" @click="saveMisAddress" />
        </div>
      </div>

      <q-banner v-if="misAddressNotice" dense rounded class="bg-orange-1 text-orange-10 q-mb-sm" data-testid="globalAdminMisAddressNotice">{{ misAddressNotice }}</q-banner>

      <q-banner v-if="!packageInMis && !archivedSelected" dense rounded class="bg-orange-1 text-orange-10 q-mb-sm" data-testid="globalAdminOrganizationMissingNotice">
        <div class="row items-center justify-between no-wrap">
          <span>Організації немає в списку МІС</span>
          <q-btn dense flat color="negative" label="Архівувати" :loading="archiving" data-testid="globalAdminArchive" @click="archiveSelected" />
        </div>
      </q-banner>

      <div v-if="organizationPackage" class="q-mb-md" data-testid="globalAdminPackage">
        <div class="text-subtitle1 q-mb-sm">{{ organizationPackage.caption || organizationPackage.fullName }}</div>
        <div v-if="organizationPackage.ehealthOrganization" class="text-caption q-mb-sm" data-testid="globalAdminEhealthCard">
          <div>ЄДРПОУ: {{ organizationPackage.ehealthOrganization.edrpou || '—' }}</div>
          <div>eHealthId: {{ organizationPackage.ehealthOrganization.ehealthId || '—' }}</div>
          <div>Ідентифікатор клієнта eHealth: {{ organizationPackage.ehealthOrganization.securityClientId || '—' }}</div>
          <div>Статус: {{ organizationPackage.ehealthOrganization.status }}</div>
        </div>
        <div v-if="organizationPackage.owner" class="text-caption q-mb-sm" data-testid="globalAdminOwner">
          Власник: {{ organizationPackage.owner.caption || ((organizationPackage.owner.lastName || '') + ' ' + (organizationPackage.owner.firstName || '')).trim() }}
        </div>
        <div class="row q-col-gutter-sm items-center q-mb-sm">
          <q-btn
            v-if="!organizationPackage.existsInLaboratory"
            color="primary"
            label="Створити в лабораторії"
            :loading="creatingOrganization"
            data-testid="globalAdminCreateOrganization"
            @click="openOwnerForm"
          />
          <!-- Організація вже є: дозволяємо повторити імпорт, щоб підтягнути нові ролі та спеціальності з МІС. -->
          <q-btn
            v-else
            color="primary"
            outline
            label="Оновити з МІС"
            :loading="creatingOrganization"
            data-testid="globalAdminResyncOrganization"
            @click="resyncOrganization"
          />
          <span v-if="organizationPackage.existsInLaboratory" class="text-caption text-positive" data-testid="globalAdminOrganizationExists">Організація вже створена</span>
          <span class="text-caption">Співробітників у пакеті: {{ organizationPackage.employeeCount }}</span>
        </div>

        <q-card v-if="ownerFormOpen" flat bordered class="q-mb-md" data-testid="globalAdminOwnerForm">
          <q-card-section>
            <div class="text-subtitle2 q-mb-xs">Власник організації</div>
            <div class="text-caption q-mb-sm">Власник входитиме в лабораторію через сервер ідентифікації. Логін, пароль і роль необов'язкові: без них організацію буде створено, а обліковий запис власника можна прив'язати пізніше.</div>
            <div class="row q-col-gutter-sm">
              <q-input dense outlined class="col-12 col-sm-4" v-model="ownerDraft.identityLogin" label="Логін власника" autocomplete="off" data-testid="globalAdminOwnerLogin" />
              <q-input dense outlined class="col-12 col-sm-4" v-model="ownerDraft.identityPassword" label="Пароль власника" type="password" autocomplete="new-password" data-testid="globalAdminOwnerPassword" />
              <q-select dense outlined class="col-12 col-sm-4" emit-value map-options :options="roles" v-model="ownerDraft.labRole" label="Роль власника" data-testid="globalAdminOwnerRole" />
            </div>
          </q-card-section>
          <q-card-actions align="right">
            <q-btn flat label="Скасувати" @click="ownerFormOpen = false" />
            <q-btn color="primary" label="Створити" :loading="creatingOrganization" data-testid="globalAdminOwnerSubmit" @click="createSelected" />
          </q-card-actions>
        </q-card>

        <q-banner v-if="ownerNote" dense rounded class="bg-orange-1 text-orange-10 q-mb-sm" data-testid="globalAdminOwnerNote">{{ ownerNote }}</q-banner>

        <div class="text-subtitle2 q-mb-xs">Підрозділи</div>
        <q-table :data="organizationPackage.departments" :columns="departmentColumns" row-key="id" dense flat bordered :pagination="{ rowsPerPage: 10 }" no-data-label="Немає підрозділів" data-testid="globalAdminDepartments" />

        <div class="text-subtitle2 q-mb-xs q-mt-sm">Підрозділи та місця провадження діяльності</div>
        <q-table :data="organizationPackage.divisions" :columns="divisionColumns" row-key="id" dense flat bordered :pagination="{ rowsPerPage: 10 }" no-data-label="Немає підрозділів еHealth" data-testid="globalAdminDivisions">
          <template v-slot:body-cell-kind="props">
            <q-td :props="props">{{ divisionKind(props.row.kind) }}</q-td>
          </template>
        </q-table>
      </div>

      <div class="text-subtitle2 q-mb-sm">Співробітники організації</div>
      <q-table
        :data="employees"
        :columns="employeeColumns"
        row-key="id"
        dense
        flat
        bordered
        :loading="loadingEmployees"
        :pagination="{ rowsPerPage: 20 }"
        no-data-label="Немає співробітників без облікового запису"
        data-testid="globalAdminEmployees"
      >
        <template v-slot:body-cell-name="props">
          <q-td :props="props">
            <span>{{ props.row.name }}</span>
            <q-badge v-if="props.row.isOwner" color="primary" label="Власник" class="q-ml-xs" />
            <div v-if="props.row.labRoles && props.row.labRoles.length" class="text-caption" data-testid="globalAdminEmployeeRoles">{{ props.row.labRoles.join(', ') }}</div>
            <div v-if="props.row.misRoleCaptions && props.row.misRoleCaptions.length" class="text-caption" data-testid="globalAdminEmployeeMisRoles">Ролі в МІС: {{ props.row.misRoleCaptions.join(', ') }}</div>
            <div v-if="props.row.mainSpeciality" class="text-caption" data-testid="globalAdminEmployeeSpeciality">Спеціальність: {{ props.row.mainSpeciality }}</div>
          </q-td>
        </template>
        <template v-slot:body-cell-speciality="props">
          <q-td :props="props">
            <span v-if="props.row.mainSpeciality">{{ props.row.mainSpeciality }}</span>
            <span v-else class="text-grey-6" data-testid="globalAdminEmployeeSpecialityEmpty">—</span>
          </q-td>
        </template>
        <template v-slot:body-cell-role="props">
          <q-td :props="props">
            <span v-if="props.row.labRoles && props.row.labRoles.length" class="text-caption" data-testid="globalAdminEmployeeLabRole">Роль у лабораторії: {{ props.row.labRoles.join(', ') }}</span>
            <q-select v-else dense outlined emit-value map-options :options="roles" v-model="drafts[props.row.id].labRole" label="Роль лабораторії" />
          </q-td>
        </template>
        <template v-slot:body-cell-account="props">
          <q-td :props="props">
            <span v-if="props.row.login" class="text-caption" data-testid="globalAdminEmployeeLogin">{{ props.row.login }}</span>
            <div v-else-if="!props.row.hasAccount" class="row q-col-gutter-sm">
              <q-input dense outlined class="col" v-model="drafts[props.row.id].identityLogin" label="Логін" autocomplete="off" />
              <q-input dense outlined class="col" v-model="drafts[props.row.id].identityPassword" label="Пароль" type="password" autocomplete="new-password" />
            </div>
            <span v-else class="text-caption">Обліковий запис уже є</span>
          </q-td>
        </template>
        <template v-slot:body-cell-actions="props">
          <q-td :props="props">
            <q-btn v-if="!props.row.labRoles || !props.row.labRoles.length" dense color="primary" label="Призначити роль" :loading="creatingEmployeeId === props.row.id" @click="createEmployee(props.row)" />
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
        { name: 'caption', label: 'Назва', field: 'caption', align: 'left' },
        { name: 'edrpou', label: 'ЄДРПОУ', field: 'edrpou', align: 'left' },
        { name: 'ehealthId', label: 'Ідентифікатор eHealth', field: 'ehealthId', align: 'left' },
        { name: 'misBaseUrl', label: 'Адреса МІС', field: 'misBaseUrl', align: 'left' }
      ],
      departmentColumns: [
        { name: 'caption', label: 'Підрозділ', field: 'caption', align: 'left' },
        { name: 'code', label: 'Код', field: 'code', align: 'left' },
        { name: 'departmentType', label: 'Тип', field: 'departmentType', align: 'left' }
      ],
      divisionColumns: [
        { name: 'caption', label: 'Назва', field: 'caption', align: 'left' },
        { name: 'kind', label: 'Вид', field: 'kind', align: 'left' },
        { name: 'ehealthId', label: 'Ідентифікатор eHealth', field: 'ehealthId', align: 'left' }
      ],
      employeeColumns: [
        { name: 'name', label: 'ПІБ', field: 'name', align: 'left' },
        { name: 'department', label: 'Підрозділ', field: 'department', align: 'left' },
        { name: 'employeeTypeCode', label: 'Тип співробітника', field: 'employeeTypeCode', align: 'left' },
        // Стовпець видимий завжди: порожнє значення теж показуємо, щоб адміністратор бачив прогалину.
        { name: 'speciality', label: 'Спеціальність', field: 'mainSpeciality', align: 'left' },
        { name: 'role', label: 'Роль', field: 'id', align: 'left' },
        { name: 'account', label: 'Обліковий запис', field: 'id', align: 'left' },
        { name: 'actions', label: '', field: 'id', align: 'right' }
      ]
    };
  },
  computed: {
    roles () {
      return Object.keys(ROLE).map(value => ({ value, label: ROLE[value] }));
    },
    addressSavedNotice () {
      return 'Адресу МІС збережено';
    },
    defaultAddressNotice () {
      return 'Використовується адреса Нашої МІС';
    },
    archivedNotice () {
      return 'Організацію архівовано';
    }
  },
  created () {
    this.loadOrganizations();
  },
  methods: {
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
      if (kind === 'EhealthLicensedUnit') return 'Місце провадження';
      if (kind === 'EhealthDivision') return 'Підрозділ';
      return kind || '—';
    },
    openOwnerForm () {
      // Форма власника відкривається порожньою: роль без значення за замовчуванням.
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
        // Архівовану організацію МІС уже не віддає: пакет не читаємо, лише показуємо стан.
        // Помилки тут бути не повинно — жодного запиту до МІС не робиться.
        this.misAddressNotice = this.archivedNotice;
        return;
      }
      // Пакет читається завжди: без збереженої адреси використовується «Наша МІС».
      await this.loadPackage(row.id);
      // Адреса в полі — та, з якої реально прочитано пакет (збережена або «Наша МІС»).
      if (this.organizationPackage && this.organizationPackage.misBaseUrl) this.misBaseUrl = this.organizationPackage.misBaseUrl;
      // Якщо своєї адреси не збережено, у полі стоїть адреса Нашої МІС — кажемо про це прямо.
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
      // Повторний імпорт: той самий POST, але без полів власника — роль і обліковий запис, які вже є, не змінюються.
      if (!this.selectedId) return;
      this.creatingOrganization = true;
      this.error = '';
      this.ownerNote = '';
      try {
        const created = await createOrganization(this.selectedId, { organizationId: this.selectedId });
        this.ownerNote = created && created.ownerNote ? created.ownerNote : 'Дані оновлено з МІС';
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
        // Власник необов'язковий: без логіна і ролі організація створюється як раніше.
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
      // Організації ще немає в лабораторії: довідника співробітників немає, запит повернув би 404.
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
