<template>
  <q-dialog :value="value" @input="$emit('input', $event)" persistent maximized-mobile>
    <q-card data-testid="createOrderDialog" style="width: 980px; max-width: 98vw">
      <q-card-section class="row items-center bg-primary text-white q-py-sm">
        <q-icon name="post_add" class="q-mr-sm" />
        <div data-guide-id="orders-new-button" class="text-subtitle1 text-weight-bold">{{ $tr('Нове направлення / замовлення') }}</div>
        <q-space />
        <q-toggle data-testid="citoToggle" v-model="form.isUrgentCito" color="deep-orange-5" keep-color :label="$tr('CITO (терміново)')" class="q-mr-md" />
        <q-toggle data-testid="anonymousToggle" v-model="form.isAnonymous" color="purple-3" keep-color icon="lock" :label="$tr('Анонімно / кодовано')" class="q-mr-md"><q-tooltip>{{ $tr('Пацієнта показано кодом; результати — лише особисто') }}</q-tooltip></q-toggle>
        <q-btn flat round dense icon="close" v-close-popup />
      </q-card-section>

      <q-form @submit.prevent="submit">
        <q-card-section class="q-gutter-y-sm" style="max-height: 70vh; overflow: auto">
          <!-- Пацієнт -->
          <div class="section-title">{{ $tr('1. Пацієнт') }}</div>
          <div v-if="!newPatientMode" class="row q-col-gutter-sm items-start">
            <div class="col-12 col-md-8">
              <patient-select data-guide-id="orders-cr-patient" v-model="patient" :rules="[v => !!v || $tr('Оберіть пацієнта')]" @create="startNewPatient" />
            </div>
            <div class="col-12 col-md-4">
              <q-btn data-guide-id="orders-cr-quick-patient" outline color="primary" icon="person_add" :label="$tr('Швидко створити пацієнта')" class="full-width" @click="startNewPatient('')" />
            </div>
            <div v-if="patient" class="col-12">
              <q-banner dense class="bg-blue-1 text-grey-9" rounded>
                <b>{{ patientName }}</b> {{ $tr('· {0} ({1} р.) · {2}', [_f('date')(patient.birthDate), patientAge, genderLabel(patient.gender)]) }}
                <span v-if="patient.phone"> · {{ patient.phone }}</span>
              </q-banner>
            </div>
          </div>
          <div v-else class="row q-col-gutter-sm">
            <div class="col-12 col-md-4"><q-input data-guide-id="orders-cr-np-last" v-model="newPatient.lastName" outlined dense :label="$tr('Прізвище *')" :rules="[v => !!v || $tr('Обов’язково')]" /></div>
            <div class="col-12 col-md-4"><q-input v-model="newPatient.firstName" outlined dense :label="$tr('Ім’я *')" :rules="[v => !!v || $tr('Обов’язково')]" /></div>
            <div class="col-12 col-md-4"><q-input v-model="newPatient.middleName" outlined dense :label="$tr('По батькові')" /></div>
            <div class="col-6 col-md-3"><q-input data-guide-id="orders-cr-np-birth" v-model="newPatient.birthDate" outlined dense type="date" :label="$tr('Дата народження *')" stack-label :rules="[v => !!v || $tr('Обов’язково')]" /></div>
            <div class="col-6 col-md-3">
              <q-select v-model="newPatient.gender" outlined dense :label="$tr('Стать *')" :options="[{ value: 'M', label: $tr('Чоловіча') }, { value: 'F', label: $tr('Жіноча') }]" emit-value map-options :rules="[v => !!v || $tr('Обов’язково')]" />
            </div>
            <div class="col-6 col-md-3"><q-input data-guide-id="orders-cr-np-phone" v-model="newPatient.phone" outlined dense :label="$tr('Телефон')" mask="+38 (###) ###-##-##" unmasked-value fill-mask /></div>
            <div class="col-6 col-md-3"><q-input v-model="newPatient.taxId" outlined dense :label="$tr('ІПН')" mask="##########" /></div>
            <div class="col-12 col-md-8"><q-input v-model="newPatient.email" outlined dense :label="$tr('E-mail (для сповіщень)')" type="email" /></div>
            <div class="col-12 col-md-4 text-right">
              <q-btn data-guide-id="orders-cr-np-back" flat color="grey-8" :label="$tr('Назад до пошуку')" icon="arrow_back" @click="newPatientMode = false" />
            </div>
            <div v-if="patientDups.length" class="col-12" data-testid="patientDuplicateWarning">
              <q-banner dense rounded class="bg-orange-1 text-grey-9">
                <template v-slot:avatar><q-icon name="person_search" color="orange-9" /></template>
                {{ $tr('Схожі картки вже є в реєстрі') }}
                <q-list dense class="q-mt-xs">
                  <q-item v-for="d in patientDups" :key="d.patientId" dense class="q-px-none">
                    <q-item-section>
                      <q-item-label>{{ d.name }} · {{ d.birthday ? _f('date')(d.birthday) : '—' }}<span v-if="d.phone"> · {{ d.phone }}</span></q-item-label>
                      <q-item-label caption>{{ (d.reasons || []).join(', ') }}</q-item-label>
                    </q-item-section>
                    <q-item-section side>
                      <q-btn dense flat no-caps color="primary" icon="how_to_reg" :label="$tr('Обрати цю картку')" :data-testid="`useExistingPatient-${d.patientId}`" @click="useExistingPatient(d.patientId)" />
                    </q-item-section>
                  </q-item>
                </q-list>
              </q-banner>
            </div>
          </div>
          <div v-if="orderDups.length" data-testid="orderDuplicateWarning">
            <q-banner dense rounded class="bg-orange-1 text-grey-9">
              <template v-slot:avatar><q-icon name="content_copy" color="orange-9" /></template>
              <div v-for="d in orderDups" :key="`${d.orderId}-${d.testCode}`">
                {{ d.message || $tr('{0} уже призначено в замовленні {1}', [d.testName || d.testCode, d.orderNumber]) }}
                <router-link :to="{ name: 'lab-order-card', params: { id: d.orderId } }" target="_blank" class="q-ml-xs">{{ $tr('Відкрити') }}</router-link>
              </div>
            </q-banner>
          </div>

          <!-- Направлення -->
          <div class="section-title q-mt-md row items-center justify-between">
            <span>{{ $tr('2. Направлення') }}</span>
            <q-btn-toggle v-model="form.referralType" dense no-caps unelevated toggle-color="primary" color="white" text-color="grey-8" :options="referralTypeOptions" data-testid="referralType" />
          </div>
          <div class="row q-col-gutter-sm">
            <template v-if="form.referralType === 'EHEALTH'">
              <div class="col-12 col-md-4">
                <q-input v-model="ehealthNumber" outlined dense :label="$tr('Номер е-направлення *')" data-testid="ehealthNumber" :error="!!referralInfo && !referralInfo.canUse && !referralInfo.serviceName" @keyup.enter="lookupReferral">
                  <template v-slot:append><q-btn flat dense icon="search" :loading="referralLoading" @click="lookupReferral" /></template>
                </q-input>
              </div>
              <div class="col-12 col-md-8">
                <q-banner v-if="referralInfo" dense rounded :class="referralInfo.canUse ? 'bg-green-1' : 'bg-red-1'" data-testid="referralInfo">
                  <template v-if="referralInfo.serviceName || referralInfo.patientName">
                    <b>{{ referralInfo.serviceName }}</b><span v-if="referralInfo.patientName"> · {{ referralInfo.patientName }}</span><span v-if="referralInfo.expirationDate"> {{ $tr('· дійсне до {0}', [_f('date')(referralInfo.expirationDate)]) }}</span><span v-if="referralInfo.statusName"> · {{ referralInfo.statusName }}</span>
                    <div data-guide-id="orders-referral-counters" v-if="referralInfo.quantityIssued != null || referralInfo.quantityRemaining != null" class="text-caption" data-testid="referralCounters">
                      {{ $tr('Виписано:') }} <b>{{ referralInfo.quantityIssued != null ? referralInfo.quantityIssued : '—' }}</b> {{ $tr('· Не отримано:') }} <b :class="referralInfo.worked ? 'text-negative' : ''">{{ referralInfo.quantityRemaining != null ? referralInfo.quantityRemaining : '—' }}</b>
                    </div>
                  </template>
                  <div v-for="(p, i) in referralInfo.problems" :key="i" :class="referralInfo.serviceName ? 'text-negative text-caption' : 'text-negative'">{{ p }}</div>
                </q-banner>
                <div v-else class="text-caption text-grey-7 q-pt-sm">{{ $tr('Знайдіть направлення ЕСОЗ — пацієнт і послуга підставляться автоматично; при видачі результатів направлення буде погашено висновком.') }}</div>
              </div>
            </template>
            <template v-if="form.referralType === 'PAPER'">
              <div class="col-6 col-md-3"><q-input data-guide-id="orders-cr-paper-number" v-model="paper.number" outlined dense :label="$tr('№ паперового направлення *')" /></div>
              <div class="col-6 col-md-3"><q-input v-model="paper.date" outlined dense type="date" stack-label :label="$tr('Дата')" /></div>
              <div class="col-12 col-md-4"><q-input data-guide-id="orders-cr-paper-entity" v-model="paper.requesterLegalEntityName" outlined dense :label="$tr('Заклад-направник *')" /></div>
              <div class="col-6 col-md-2"><q-input v-model="paper.requesterLegalEntityEdrpou" outlined dense :label="$tr('ЄДРПОУ')" mask="########" /></div>
              <div class="col-6 col-md-4"><q-input data-guide-id="orders-cr-paper-doc" v-model="paper.requesterEmployeeName" outlined dense :label="$tr('Лікар-направник')" /></div>
            </template>
            <template v-if="form.referralType === 'EXTERNAL_CLINIC'">
              <div class="col-12 col-md-4"><q-input data-guide-id="orders-cr-clinic-name" v-model="form.referrerOrganizationName" outlined dense :label="$tr('Клініка-партнер *')" /></div>
              <div class="col-6 col-md-2"><q-input v-model="form.referrerOrganizationEdrpou" outlined dense :label="$tr('ЄДРПОУ')" mask="########" /></div>
              <div class="col-6 col-md-3"><q-input data-guide-id="orders-cr-clinic-doc" v-model="form.referrerDoctorName" outlined dense :label="$tr('Лікар клініки')" /></div>
              <div class="col-12 col-md-3"><q-input data-guide-id="orders-cr-clinic-num" v-model="form.referrerNumber" outlined dense :label="$tr('№ направлення клініки')" /></div>
            </template>
            <div class="col-12 col-md-4">
              <q-select v-model="form.doctorId" data-testid="orderDoctor" data-guide-id="orders-f-doctor" outlined dense clearable :label="form.referralType === 'INTERNAL' ? $tr('Лікар закладу *') : $tr('Лікар-замовник')" :options="doctorOptions" emit-value map-options use-input input-debounce="0" @filter="filterDoctors" />
            </div>
            <div class="col-12 col-md-4">
              <q-select data-guide-id="orders-f-dept" data-testid="orderDepartment" v-model="form.departmentId" outlined dense clearable :label="$tr('Відділення')" :options="departmentOptions" emit-value map-options @input="onDepartmentChange" />
            </div>
            <div class="col-12">
              <q-input v-model="form.clinicalNotes" outlined dense autogrow :label="$tr('Клінічні дані / діагноз (МКХ-10), коментар')" />
            </div>
            <div v-if="canConsent" class="col-12" data-testid="createOrderConsents">
              <div class="text-caption text-grey-8">{{ $tr('Згода пацієнта на передачу даних') }}</div>
              <div class="row items-center q-gutter-sm">
                <q-option-group v-model="consentKinds" :options="consentOptions" type="checkbox" inline dense />
                <q-select v-if="consentKinds.length" v-model="consentMethod" :options="consentMethods" emit-value map-options outlined dense :label="$tr('Спосіб')" style="min-width: 160px" />
              </div>
            </div>
          </div>

          <!-- Послуги -->
          <div class="section-title q-mt-md row items-center justify-between">
            <span>{{ $tr('3. Послуги та показники') }}</span>
            <q-btn-toggle v-model="pickMode" dense no-caps unelevated toggle-color="primary" color="white" text-color="grey-8" :options="[{ value: 'lists', label: $tr('Списки') }, { value: 'matrix', label: $tr('Матриця призначень') }]" data-testid="pickMode" />
          </div>
          <order-matrix v-if="pickMode === 'matrix'" :value="{ profileIds: form.profileIds, testIds: form.testIds }" height="34vh" @input="onMatrix" />
          <div v-show="pickMode === 'lists'" class="row q-col-gutter-sm">
            <div class="col-12 col-md-6">
              <q-select data-testid="profileSelect"
                v-model="form.profileIds"
                outlined dense multiple use-chips use-input input-debounce="0"
                :label="$tr('Профілі (послуги)')"
                :options="profileOptionsFiltered"
                emit-value map-options
                @filter="filterProfiles"
              >
                <template v-slot:option="scope">
                  <q-item v-bind="scope.itemProps" v-on="scope.itemEvents">
                    <q-item-section>
                      <q-item-label>{{ scope.opt.label }}</q-item-label>
                      <q-item-label caption>{{ $tr('{0} · {1} показн. · TAT {2} год', [categoryLabel(scope.opt.item.category), (scope.opt.item.items || []).length, scope.opt.item.turnaroundHours]) }}</q-item-label>
                    </q-item-section>
                    <q-item-section side><span class="text-weight-bold">{{ scope.opt.item.price | money }}</span></q-item-section>
                  </q-item>
                </template>
              </q-select>
            </div>
            <div class="col-12 col-md-6">
              <q-select data-testid="testSelect"
                v-model="form.testIds"
                outlined dense multiple use-chips use-input input-debounce="0"
                :label="$tr('Окремі показники (тести)')"
                :options="testOptionsFiltered"
                emit-value map-options
                @filter="filterTests"
              >
                <template v-slot:option="scope">
                  <q-item v-bind="scope.itemProps" v-on="scope.itemEvents">
                    <q-item-section>
                      <q-item-label>{{ scope.opt.label }}</q-item-label>
                      <q-item-label caption>{{ [scope.opt.item.unit, biomaterialName(scope.opt.item.biomaterialTypeId)].filter(Boolean).join(' · ') }}</q-item-label>
                    </q-item-section>
                  </q-item>
                </template>
              </q-select>
            </div>
          </div>

          <!-- План пробірок (сервер, ) + ціна -->
          <div class="row q-col-gutter-md q-mt-xs">
            <div class="col-12 col-md-7">
              <div class="medlink-card" data-testid="tubePlanCard">
                <div class="medlink-card__title">
                  <span><q-icon name="science" class="q-mr-xs" />{{ $tr('План пробірок у порядку забору') }}</span>
                  <span class="text-grey-6 text-caption"><q-spinner v-if="planLoading" size="14px" class="q-mr-xs" />{{ $tr('{0} пробірк.', [planItems.length]) }}</span>
                </div>
                <q-banner v-for="(w, i) in planWarnings" :key="i" dense class="bg-orange-1 text-deep-orange-9 q-ma-sm" rounded>
                  <template v-slot:avatar><q-icon name="warning" color="deep-orange" /></template>{{ w }}
                </q-banner>
                <tube-plan-list v-if="planItems.length" :items="planItems" />
                <div v-else-if="planError" class="q-pa-md text-negative text-caption">{{ planError }}</div>
                <div v-else class="q-pa-md text-grey-6 text-caption">{{ $tr('Оберіть послуги — тут з’явиться перелік пробірок.') }}</div>
              </div>
            </div>
            <div class="col-12 col-md-5">
              <div class="medlink-card q-pa-md">
                <div class="row items-center justify-between"><span class="text-grey-7">{{ $tr('Показників усього') }}</span><b>{{ allTestCodes.length }}</b></div>
                <div class="row items-center justify-between"><span class="text-grey-7">{{ $tr('Профілів') }}</span><b>{{ form.profileIds.length }}</b></div>
                <div class="row items-center justify-between"><span class="text-grey-7">{{ $tr('Пробірок до забору') }}</span><b>{{ planItems.length }}</b></div>
                <q-separator class="q-my-sm" />
                <q-select v-model="payerId" outlined dense emit-value map-options :options="payerOptions" :label="$tr('Платник')" data-testid="payerSelect" class="q-mb-xs" />
                <div v-if="selectedPayer && selectedPayer.requiresPolicy" class="q-mb-xs">
                  <div v-if="policies.length" class="row no-wrap items-center q-gutter-xs">
                    <q-select data-guide-id="orders-policy" v-model="policyId" outlined dense emit-value map-options :options="policyOptions" :label="$tr('Поліс пацієнта')" class="col" @input="policyCheck = null" />
                    <q-btn v-if="canCheckPolicy" flat dense round icon="verified_user" color="primary" :disable="!policyId" :loading="policyChecking" data-testid="policyCheck" @click="checkPolicy"><q-tooltip>{{ $tr('Перевірити поліс у страховій') }}</q-tooltip></q-btn>
                  </div>
                  <div v-if="policyCheck" class="text-caption q-mt-xs" :class="policyCheck.status === 'VALID' ? 'text-positive' : 'text-negative'" data-testid="policyCheckResult">{{ policyCheck.statusLabel }}<span v-if="policyCheck.status === 'VALID' && policyCheck.franchiseAmount"> {{ $tr('· франшиза {0} грн', [Number(policyCheck.franchiseAmount).toFixed(2)]) }}</span></div>
                  <div v-else class="row q-gutter-xs items-center">
                    <q-input v-model="newPolicy.number" outlined dense :label="$tr('№ полісу *')" class="col" />
                    <q-input v-model="newPolicy.validTo" outlined dense type="date" stack-label :label="$tr('Дійсний до')" class="col" />
                    <q-btn dense unelevated color="primary" icon="add" :disable="!newPolicy.number || !patient" @click="addPolicy"><q-tooltip>{{ $tr('Додати поліс пацієнту') }}</q-tooltip></q-btn>
                  </div>
                </div>
                <q-input data-guide-id="orders-auth" v-if="selectedPayer && selectedPayer.requiresAuthorization" v-model="authorizationNumber" outlined dense :label="$tr('№ гарантійного листа *')" class="q-mb-xs" />
                <div v-if="payerId === 'AUTO' && quote" class="text-caption text-grey-7 q-mb-xs">{{ $tr('Визначено:') }} <b>{{ quote.payerName }}</b><span v-if="quote.policyNumber"> {{ $tr('· поліс {0}', [quote.policyNumber]) }}</span></div>
                <q-banner v-if="quote && quote.warning" dense rounded class="bg-orange-1 text-deep-orange-9 q-mb-xs">{{ quote.warning }}</q-banner>
                <template v-if="quote">
                  <div v-for="l in quote.lines" :key="l.code" class="row justify-between text-caption">
                    <span>{{ l.name || $store.getters['dictionaries/profileName'](l.code) }}<span v-if="l.isPackage" class="text-primary"> {{ $tr('(пакет)') }}</span><span v-if="l.isNotCovered" class="text-deep-orange-8"> {{ $tr('· не покривається') }}</span></span>
                    <span>{{ l.amount | money }}</span>
                  </div>
                  <q-separator class="q-my-xs" />
                  <div class="row items-center justify-between"><span class="text-grey-7">{{ $tr('Сплачує {0}', [quote.payerKind === 'PATIENT' ? $tr('пацієнт') : quote.payerName]) }}</span><b>{{ (quote.payerKind === 'PATIENT' ? quote.patientAmount : quote.payerAmount) | money }}</b></div>
                </template>
                <div class="row items-center justify-between text-h6" data-testid="patientToPay"><span>{{ $tr('До сплати пацієнтом') }}</span><span class="text-primary">{{ (quote ? quote.patientAmount : 0) | money }}</span></div>
                <div v-if="form.isUrgentCito" class="text-caption text-deep-orange-7 q-mt-xs"><q-icon name="bolt" /> {{ $tr('CITO — пріоритетна черга та окрема позначка на етикетках') }}</div>
                <div v-if="form.isAnonymous" class="text-caption text-purple-8 q-mt-xs" data-testid="anonymousHint"><q-icon name="lock" /> {{ $tr('Анонімно — після реєстрації пацієнту видається код і одноразовий PIN; на етикетках і бланку лише код, сповіщення не надсилаються') }}</div>
              </div>
            </div>
          </div>
        </q-card-section>

        <q-card-actions align="right" class="bg-grey-1">
          <div v-if="submitError" class="text-negative text-caption q-mr-md ellipsis" style="max-width: 50%">{{ submitError }}</div>
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn data-testid="createOrderSubmit" type="submit" color="primary" icon="save" :label="$tr('Створити замовлення')" :loading="saving" :disable="!canSubmit" />
        </q-card-actions>
      </q-form>
    </q-card>
  </q-dialog>
</template>

<script>
import { tr as _tr } from '@/i18n';
import PatientSelect from '../../../components/common/PatientSelect.vue';
import OrderMatrix from '../../../components/orders/OrderMatrix.vue';
import TubePlanList from '../../../components/samples/TubePlanList.vue';
import { patientDisplay, genderLabel, ageFromBirthDate } from '../../../utils/format';
import { allows } from '../../../utils/resultRules';
import { notifyOrderWarnings } from '../../../utils/orderWarnings';
import { categoryLabel } from '../../../utils/statuses';

const emptyPaper = () => ({ number: '', date: '', requesterLegalEntityName: '', requesterLegalEntityEdrpou: '', requesterEmployeeName: '' });
const emptyForm = () => ({
  isUrgentCito: false,
  isAnonymous: false,
  referralType: 'SELF',
  referrerOrganizationName: '',
  referrerOrganizationEdrpou: '',
  referrerDoctorName: '',
  referrerNumber: '',
  doctorId: null,
  departmentId: null,
  ehealthReferralId: '',
  clinicalNotes: '',
  profileIds: [],
  testIds: []
});

export default {
  name: 'CreateOrderDialog',
  components: { PatientSelect, OrderMatrix, TubePlanList },
  props: { value: Boolean },
  data () {
    return {
      pickMode: 'lists',
      patient: null,
      newPatientMode: false,
      newPatient: { lastName: '', firstName: '', middleName: '', birthDate: '', gender: null, phone: '', taxId: '', email: '' },
      form: emptyForm(),
      saving: false,
      submitError: '',
      profileFilter: '',
      testFilter: '',
      doctorFilter: '',
      ehealthNumber: '',
      referralInfo: null,
      referralLoading: false,
      paper: emptyPaper(),
      referralTypeOptions: [
        { value: 'SELF', label: _tr('Самозвернення') }, { value: 'INTERNAL', label: _tr('Внутрішнє') }, { value: 'EHEALTH', label: _tr('Е-направлення') },
        { value: 'PAPER', label: _tr('Паперове') }, { value: 'EXTERNAL_CLINIC', label: _tr('Клініка-партнер') }
      ],
      payers: [],
      payerId: 'AUTO',
      policies: [],
      policyId: null, policyCheck: null, policyChecking: false, insurerCodes: [],
      newPolicy: { number: '', validTo: '' },
      authorizationNumber: '',
      consentKinds: [],
      consentMethod: 'WRITTEN',
      consentOptions: [{ label: _tr('Клініка-направник'), value: 'CLINIC' }, { label: _tr('Страхова'), value: 'INSURER' }, { label: _tr('Зовнішня лабораторія'), value: 'EXTERNAL_LAB' }],
      consentMethods: [{ label: _tr('Письмова'), value: 'WRITTEN' }, { label: _tr('Електронна'), value: 'ELECTRONIC' }, { label: _tr('Усна'), value: 'VERBAL' }],
      quote: null,
      quoteTimer: null,
      plan: null,
      planLoading: false,
      planError: '',
      planTimer: null,
      planSeq: 0,
      patientDups: [],
      patientDupTimer: null,
      patientDupSeq: 0,
      orderDups: [],
      orderDupTimer: null,
      orderDupSeq: 0
    };
  },
  computed: {
    canConsent () { return allows(this.$store.state.context.rights, 'OrderConsentManage'); },
    profiles () { return this.$store.getters['dictionaries/items']('profiles').filter(p => p.isActive !== false); },
    tests () { return this.$store.getters['dictionaries/items']('tests').filter(t => t.isActive !== false); },
    biomaterials () { return this.$store.getters['dictionaries/items']('biomaterials'); },
    tubeTypes () { return this.$store.getters['dictionaries/items']('tube-types'); },
    employees () { return this.$store.getters['dictionaries/items']('employees'); },
    departmentOptions () { return this.$store.getters['dictionaries/options']('departments'); },
    /** Лікарі за відділенням направлення; якщо відділення не обрано або в ньому немає лікарів — усі лікарі закладу (запасний варіант — усі співробітники). */
    doctorPool () {
      const doctors = this.employees.filter(e => e.isDoctor);
      const pool = doctors.length ? doctors : this.employees;
      const inDept = this.form.departmentId ? pool.filter(e => e.departmentId === this.form.departmentId) : [];
      return inDept.length ? inDept : pool;
    },
    doctorOptions () {
      const f = this.doctorFilter.toLowerCase();
      return this.doctorPool
        .map(e => ({ value: e.id, label: e.fullName || e.name, caption: e.position }))
        .filter(o => !f || (o.label || '').toLowerCase().includes(f));
    },
    profileOptionsFiltered () {
      const f = this.profileFilter.toLowerCase();
      return this.profiles.filter(p => !f || `${p.name} ${p.code}`.toLowerCase().includes(f)).map(p => ({ value: p.id, label: p.name, item: p }));
    },
    testOptionsFiltered () {
      const f = this.testFilter.toLowerCase();
      return this.tests.filter(t => !f || `${t.name} ${t.code}`.toLowerCase().includes(f)).map(t => ({ value: t.id, label: t.name, item: t }));
    },
    selectedProfiles () { return this.profiles.filter(p => this.form.profileIds.includes(p.id)); },
    selectedTests () {
      const ids = new Set(this.form.testIds);
      this.selectedProfiles.forEach(p => (p.items || []).forEach(i => ids.add(i.testId)));
      return this.tests.filter(t => ids.has(t.id));
    },
    allTestCodes () { return this.selectedTests.map(t => t.code); },
    totalPrice () {
      const profiles = this.selectedProfiles.reduce((s, p) => s + (Number(p.price) || 0), 0);
      const inProfiles = new Set();
      this.selectedProfiles.forEach(p => (p.items || []).forEach(i => inProfiles.add(i.testId)));
      const singles = this.tests.filter(t => this.form.testIds.includes(t.id) && !inProfiles.has(t.id)).reduce((s, t) => s + (Number(t.price) || 0), 0);
      return profiles + singles;
    },
    planItems () {
      return ((this.plan && this.plan.tubes) || []).map(t => ({
        key: String(t.index), index: t.index, color: t.colorCode, tubeName: t.tubeName, biomaterialName: t.biomaterialName,
        tests: t.tests, usedVolumeMl: t.usedVolumeMl, capacityMl: t.capacityMl, reasonTexts: t.reasonTexts,
        isSeparate: t.isSeparate, inversionsCount: t.inversionsCount, barcode: t.existingBarcode, existing: !!t.existingSampleId
      }));
    },
    planWarnings () { return (this.plan && this.plan.warnings) || []; },
    payerOptions () {
      return [{ value: 'AUTO', label: _tr('Автоматично (поліс / НСЗУ з е-направлення / каса)') }]
        .concat(this.payers.filter(p => p.isActive).map(p => ({ value: p.id, label: `${p.name} · ${p.kindName}` })));
    },
    selectedPayer () { return this.payers.find(p => p.id === this.payerId || p.code === this.payerId) || null; },
    canCheckPolicy () { return !!this.selectedPayer && this.insurerCodes.includes(this.selectedPayer.code); },
    policyOptions () { return this.policies.filter(p => !this.selectedPayer || p.payerId === this.selectedPayer.id).map(p => ({ value: p.id, label: `${p.policyNumber} · ${p.payerName}` })); },
    patientName () { return patientDisplay(this.patient); },
    patientAge () { return ageFromBirthDate(this.patient && this.patient.birthDate); },
    canSubmit () {
      const hasPatient = this.newPatientMode ? (this.newPatient.lastName && this.newPatient.firstName && this.newPatient.birthDate && this.newPatient.gender) : !!this.patient;
      return hasPatient && (this.form.profileIds.length || this.form.testIds.length) && !this.saving;
    }
  },
  watch: {
    'form.profileIds' () { this.schedulePlan(); this.scheduleOrderDupCheck(); },
    'form.testIds' () { this.schedulePlan(); this.scheduleOrderDupCheck(); },
    payerId () { this.scheduleQuote(); },
    patient (p) { this.loadPolicies(p); this.scheduleQuote(); this.scheduleOrderDupCheck(); },
    newPatientMode () { this.patientDups = []; this.scheduleOrderDupCheck(); },
    newPatient: { deep: true, handler () { this.schedulePatientDupCheck(); } },
    value: {
      // immediate: діалог може бути відкритий одразу при завантаженні сторінки (?create=1)
      immediate: true,
      handler (v) {
        if (v) {
          this.reset();
          const defaults = Promise.resolve(this.$api.referralDefaults()).catch(() => null);
          Promise.all([this.$store.dispatch('dictionaries/loadMany', ['profiles', 'tests', 'biomaterials', 'tube-types', 'employees', 'departments']), defaults])
            .then(([, d]) => this.applyCurrentUser(d));
        }
      }
    }
  },
  methods: {
    genderLabel,
    schedulePlan () {
      clearTimeout(this.planTimer);
      this.planTimer = setTimeout(this.loadPlan, 300);
      this.scheduleQuote();
    },
    schedulePatientDupCheck () {
      clearTimeout(this.patientDupTimer);
      this.patientDupTimer = setTimeout(this.checkPatientDups, 500);
    },
    async checkPatientDups () {
      const np = this.newPatient;
      const phone = (np.phone || '').replace(/\D/g, '');
      const enough = this.newPatientMode && (((np.lastName || '').trim().length >= 2 && (np.firstName || np.birthDate)) || (np.taxId || '').length === 10 || phone.length >= 9);
      const seq = ++this.patientDupSeq;
      if (!enough) { this.patientDups = []; return; }
      try {
        const res = await this.$api.patientDuplicates({ lastName: np.lastName, firstName: np.firstName, birthday: np.birthDate || null, phone: phone || null, ipn: np.taxId || null });
        if (seq === this.patientDupSeq && this.newPatientMode) this.patientDups = ((res && res.items) || []).slice(0, 5);
      } catch (e) { if (seq === this.patientDupSeq) this.patientDups = []; }
    },
    async useExistingPatient (id) {
      try {
        const p = await this.$api.getPatient(id);
        this.patient = { ...p, display: p.fullName || [p.lastName, p.firstName, p.secondName].filter(Boolean).join(' ') };
        this.newPatientMode = false;
        this.patientDups = [];
      } catch (e) { this.$q.notify({ type: 'negative', message: e.userMessage || _tr('Не вдалося відкрити картку пацієнта') }); }
    },
    scheduleOrderDupCheck () {
      clearTimeout(this.orderDupTimer);
      this.orderDupTimer = setTimeout(this.checkOrderDups, 400);
    },
    async checkOrderDups () {
      const seq = ++this.orderDupSeq;
      if (this.newPatientMode || !this.patient || !this.patient.id || (!this.form.profileIds.length && !this.form.testIds.length)) { this.orderDups = []; return; }
      try {
        const res = await this.$api.orderDuplicateCheck({ patientId: this.patient.id, profileIds: this.form.profileIds, testIds: this.form.testIds });
        if (seq === this.orderDupSeq) this.orderDups = Array.isArray(res) ? res : [];
      } catch (e) { if (seq === this.orderDupSeq) this.orderDups = []; }
    },
    scheduleQuote () {
      clearTimeout(this.quoteTimer);
      this.quoteTimer = setTimeout(this.loadQuote, 350);
    },
    async loadQuote () {
      if (!this.form.profileIds.length && !this.form.testIds.length) { this.quote = null; return; }
      try {
        this.quote = await this.$api.billingQuote({
          profileIds: this.form.profileIds, testIds: this.form.testIds, payerId: this.payerId === 'AUTO' ? null : this.payerId,
          patientId: this.patient && this.patient.id, ehealthReferralNumber: this.form.referralType === 'EHEALTH' ? this.ehealthNumber : null
        });
      } catch (e) { this.quote = null; }
    },
    async loadPayers () { try { this.payers = await this.$api.payers(); } catch (e) { this.payers = []; } },
    async loadIntegrations () { try { const s = await this.$api.integrationsStatus(); this.insurerCodes = (s && s.insurance && s.insurance.payers) || []; } catch (e) { this.insurerCodes = []; } },
    async checkPolicy () {
      this.policyChecking = true;
      try { this.policyCheck = await this.$api.checkPatientInsurance(this.patient.id, this.policyId); } catch (e) { this.notifyError ? this.notifyError(e) : this.$q.notify({ type: 'negative', message: e.message }); } finally { this.policyChecking = false; }
    },
    async loadPolicies (p) {
      this.policies = []; this.policyId = null; this.policyCheck = null;
      if (!p || !p.id) return;
      try { this.policies = (await this.$api.patientInsurances(p.id)).filter(x => x.isValid); this.policyId = this.policies.length ? this.policies[0].id : null; } catch (e) { this.policies = []; }
    },
    async addPolicy () {
      try {
        await this.$api.addPatientInsurance(this.patient.id, { payerId: this.selectedPayer.id, policyNumber: this.newPolicy.number, validTo: this.newPolicy.validTo || null });
        this.newPolicy = { number: '', validTo: '' };
        await this.loadPolicies(this.patient);
        this.scheduleQuote();
      } catch (e) { this.$q.notify({ type: 'negative', message: e.userMessage || _tr('Не вдалося додати поліс') }); }
    },
    async loadPlan () {
      const body = { profileIds: this.form.profileIds, testIds: this.form.testIds };
      if (!body.profileIds.length && !body.testIds.length) { this.plan = null; this.planError = ''; return; }
      const seq = ++this.planSeq;
      this.planLoading = true;
      try {
        const plan = await this.$api.tubePlan(body);
        if (seq === this.planSeq) { this.plan = plan; this.planError = ''; }
      } catch (e) {
        if (seq === this.planSeq) { this.plan = null; this.planError = e.userMessage || _tr('Не вдалося побудувати план пробірок'); }
      } finally {
        if (seq === this.planSeq) this.planLoading = false;
      }
    },
    async lookupReferral () {
      if (!this.ehealthNumber) return;
      this.referralLoading = true;
      try {
        const info = await this.$api.lookupEhealthReferral(this.ehealthNumber.trim(), this.patient && this.patient.id);
        this.referralInfo = info;
        if (info.canUse && !this.patient && info.patientId) {
          try { const p = await this.$api.getPatient(info.patientId); this.patient = { ...p, display: p.fullName || [p.lastName, p.firstName, p.secondName].filter(Boolean).join(' ') }; } catch (e) { /* пацієнта оберуть вручну */ }
        }
        (info.matchingProfiles || []).forEach(p => { if (!this.form.profileIds.includes(p.id)) this.form.profileIds.push(p.id); });
      } catch (e) {
        let esozOff = false;
        try { const st = await this.$api.ehealthSession(); esozOff = !st || (st.level || 'L0') === 'L0'; } catch (e2) { esozOff = false; }
        this.referralInfo = {
          canUse: false,
          problems: [esozOff
            ? _tr('ЄСОЗ не підключено, тому е-направлення не вдалося перевірити. Увійдіть в ЄСОЗ (значок «ЄСОЗ» у верхній панелі) і повторіть пошук.')
            : (e.userMessage || _tr('Направлення не знайдено'))]
        };
      } finally {
        this.referralLoading = false;
      }
    },
    /**
     * Відділення і лікар за поточним користувачем; обидва поля можна змінити. Лікар — він сам і його відділення.
     * Реєстратор, медсестра — типові значення сервера (GET /context/referral-defaults): клінічне відділення свого підрозділу
     * або відділення з останнього направлення, лікар — черговий цього відділення. Заповнюються лише порожні поля.
     */
    applyCurrentUser (defaults) {
      const me = this.$store.getters['context/currentEmployee'];
      if (!this.value) return;
      if (me && (me.isDoctor || (this.employees.find(e => e.id === me.id) || {}).isDoctor)) {
        if (!this.form.departmentId && me.departmentId) this.form.departmentId = me.departmentId;
        if (!this.form.doctorId) this.form.doctorId = me.id;
        return;
      }
      const d = defaults || null;
      if (!d || !d.departmentId) return;
      if (!this.form.departmentId) this.form.departmentId = d.departmentId;
      if (!this.form.doctorId && d.doctorId && this.form.departmentId === d.departmentId) this.form.doctorId = d.doctorId;
    },
    onDepartmentChange () {
      // лікар іншого відділення не лишається в полі: список лікарів відділення підставляється за вибором
      if (this.form.doctorId && this.form.departmentId && !this.doctorPool.some(e => e.id === this.form.doctorId)) this.form.doctorId = null;
    },
    reset () {
      this.payerId = 'AUTO';
      this.policies = []; this.policyId = null; this.authorizationNumber = ''; this.quote = null;
      this.consentKinds = []; this.consentMethod = 'WRITTEN';
      this.loadPayers();
      this.loadIntegrations();
      this.ehealthNumber = '';
      this.referralInfo = null;
      this.paper = emptyPaper();
      this.plan = null;
      this.planError = '';
      this.patient = null;
      this.newPatientMode = false;
      this.form = emptyForm();
      this.applyCurrentUser();
      this.submitError = '';
      this.newPatient = { lastName: '', firstName: '', middleName: '', birthDate: '', gender: null, phone: '', taxId: '', email: '' };
      this.patientDups = []; this.orderDups = [];
    },
    startNewPatient (query) {
      this.newPatientMode = true;
      const parts = (query || '').trim().split(/\s+/);
      if (parts[0]) this.newPatient.lastName = parts[0];
      if (parts[1]) this.newPatient.firstName = parts[1];
      if (parts[2]) this.newPatient.middleName = parts[2];
    },
    biomaterialName (id) {
      const b = this.biomaterials.find(x => x.id === id);
      return b ? b.name : '';
    },
    categoryLabel,
    onMatrix (sel) { this.form.profileIds = sel.profileIds || []; this.form.testIds = sel.testIds || []; },
    filterProfiles (val, update) { update(() => { this.profileFilter = val || ''; }); },
    filterTests (val, update) { update(() => { this.testFilter = val || ''; }); },
    filterDoctors (val, update) { update(() => { this.doctorFilter = val || ''; }); },
    async submit () {
      this.saving = true;
      this.submitError = '';
      const body = {
        ...this.form,
        ehealthReferralId: null,
        ehealthReferralNumber: this.form.referralType === 'EHEALTH' ? (this.ehealthNumber || '').trim() : null,
        paperReferral: this.form.referralType === 'PAPER' ? { ...this.paper, date: this.paper.date || null } : null,
        clinicalNotes: this.form.clinicalNotes || null,
        payerId: this.payerId && this.payerId !== 'AUTO' ? this.payerId : null,
        patientInsuranceId: this.selectedPayer && this.selectedPayer.requiresPolicy ? this.policyId : null,
        authorizationNumber: this.authorizationNumber || null,
        consents: this.canConsent && this.consentKinds.length ? this.consentKinds.map(k => ({ recipientKind: k, granted: true, method: this.consentMethod })) : []
      };
      ['referrerOrganizationName', 'referrerOrganizationEdrpou', 'referrerDoctorName', 'referrerNumber'].forEach(k => { if (this.form.referralType !== 'EXTERNAL_CLINIC' || !body[k]) body[k] = null; });
      if (this.newPatientMode) body.newPatient = { ...this.newPatient };
      else body.patientId = this.patient.id;
      try {
        const order = await this.$api.createOrder(body);
        this.$q.notify({ type: 'positive', message: _tr('Замовлення {0} створено', [order.orderNumber || '']) });
        notifyOrderWarnings(this.$q, order);
        // FR-GAP-004.5: код і одноразовий PIN анонімного замовлення показуються лише зараз (у БД — хеш PIN)
        if (order.isAnonymous && order.anonymousPin) this.$q.dialog({ title: _tr('Код і PIN для пацієнта'), message: _tr('Код: {0}<br>PIN: <b>{1}</b><br>PIN показується один раз — передайте його пацієнту.', [order.anonymousCode, order.anonymousPin]), html: true, persistent: true });
        this.$emit('created', order);
        this.$emit('input', false);
      } catch (e) {
        // FR-TL-027: кредитний ліміт платника в режимі BLOCK — замовлення понад ліміт дозволяє співробітник із правом і причиною
        const problem = e.response && e.response.data;
        if (problem && problem.code === 'CREDIT_LIMIT_EXCEEDED' && !body.creditLimitOverrideReason) {
          this.saving = false;
          this.$q.dialog({ title: _tr('Перевищено кредитний ліміт платника'), message: _tr('{0}<br><br>Причина дозволу замовлення понад ліміт:', [problem.detail || '']), html: true, prompt: { model: '', type: 'text' }, cancel: _tr('Скасувати'), ok: _tr('Дозволити') })
            .onOk(reason => { if ((reason || '').trim()) { this.form.creditLimitOverrideReason = reason.trim(); this.submit(); } });
          return;
        }
        this.submitError = e.userMessage || _tr('Не вдалося створити замовлення');
      } finally {
        this.saving = false;
      }
    }
  }
};
</script>
