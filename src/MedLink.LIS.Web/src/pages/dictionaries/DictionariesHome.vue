<template>
  <div data-guide-id="dicts-home" class="dictionaries-home">
    <page-header :title="$tr('Довідники лабораторії')" icon="fas fa-book-medical" :subtitle="$tr('Номенклатура ЛІС: біоматеріали, пробірки, методики, показники, послуги, моделі аналізаторів, reflex-правила, мікробіологія, організаційна структура')" :breadcrumbs="[{ label: $tr('Довідники') }]" />
    <div class="row q-col-gutter-md">
      <div v-for="d in list" :key="d.name" class="col-12 col-sm-6 col-lg-4">
        <router-link :to="{ name: 'lab-dictionary', params: { name: d.name } }" style="text-decoration: none">
          <div data-guide-id="dicts-card" class="medlink-card q-pa-md dict-card">
            <div class="row items-center no-wrap">
              <q-avatar color="blue-1" text-color="primary" :icon="d.icon" size="44px" class="q-mr-md" />
              <div>
                <div class="text-subtitle1 text-weight-bold text-grey-9">{{ d.title }}</div>
                <div class="text-caption text-grey-7">{{ d.description }}</div>
              </div>
            </div>
          </div>
        </router-link>
      </div>
      <div class="col-12 col-sm-6 col-lg-4">
        <router-link :to="{ name: 'lab-norms' }" style="text-decoration: none">
          <div data-guide-id="dicts-card" data-testid="dictCard-lab-norms" class="medlink-card q-pa-md dict-card">
            <div class="row items-center no-wrap">
              <q-avatar color="teal-1" text-color="teal-8" icon="fas fa-sliders-h" size="44px" class="q-mr-md" />
              <div><div class="text-subtitle1 text-weight-bold text-grey-9">{{ $tr('Норми та каскад референсів') }}</div><div class="text-caption text-grey-7">{{ $tr('Картка послуги, шари норм за статтю/віком/вагітністю/МКХ-10, резолвер') }}</div></div>
            </div>
          </div>
        </router-link>
      </div>
      <div v-if="pathAllowed" class="col-12 col-sm-6 col-lg-4">
        <router-link :to="{ name: 'lab-path-dictionaries' }" style="text-decoration: none" data-testid="pathDictionariesCard">
          <div data-guide-id="dicts-card" class="medlink-card q-pa-md dict-card">
            <div class="row items-center no-wrap">
              <q-avatar color="teal-1" text-color="teal-8" icon="fas fa-book-medical" size="44px" class="q-mr-md" />
              <div><div class="text-subtitle1 text-weight-bold text-grey-9">{{ $tr('Довідники патоморфології (усі разом)') }}</div><div class="text-caption text-grey-7">{{ $tr('Усі довідники ПГД та цитології на одному екрані з вкладками') }}</div></div>
            </div>
          </div>
        </router-link>
      </div>
    </div>
  </div>
</template>

<script>
import { DICTIONARY_LIST } from './dictionarySchemas';
import { routeAllowed } from '../../utils/menuAccess';
export default {
  name: 'DictionariesHome',
  computed: {
    list () { return DICTIONARY_LIST; },
    pathAllowed () { return routeAllowed('lab-path-dictionaries', this.$store.state.context.rights, this.$store.getters['context/modules']); }
  }
};
</script>

<style scoped>
.dict-card { transition: box-shadow .15s; height: 100%; }
.dict-card:hover { box-shadow: 0 4px 12px rgba(0,0,0,0.10); }
</style>
