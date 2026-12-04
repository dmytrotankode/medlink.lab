<template>
  <div class="row no-wrap q-gutter-xs scroll sample-steps" style="overflow-x: auto" data-testid="sampleSteps">
    <div
      v-for="(s, i) in steps"
      :key="s.code"
      class="pipeline-step col"
      :class="{ 'pipeline-step--done': s.done, 'pipeline-step--active': s.active }"
      style="min-width: 118px"
      :data-testid="'sampleStep-' + s.code"
    >
      <div class="pipeline-num">
        <q-icon v-if="s.done" name="check" size="14px" />
        <span v-else>{{ i + 1 }}</span>
      </div>
      <div class="column" style="line-height: 1.15">
        <span>{{ s.label }}</span>
        <span class="text-caption" :class="s.done ? 'text-grey-8' : 'text-grey-5'">{{ s.when || '—' }}</span>
        <span v-if="s.who" class="text-caption text-grey-8">{{ s.who }}</span>
      </div>
    </div>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import { formatDateTime } from '../../utils/format';

/** Шлях однієї пробірки: реєстрація → забір → прийом → прилад; під кожним кроком час і виконавець. */
export default {
  name: 'SampleSteps',
  props: {
    sample: { type: Object, required: true },
    registeredAt: { type: String, default: null },
    /** Назва приладу, на який направлено показники проби; не задано — крок «Прилад» не показується. */
    analyzer: { type: String, default: undefined }
  },
  computed: {
    steps () {
      const s = this.sample || {};
      const collected = !!s.collectedAt && s.status !== 'PENDING';
      const received = !!s.receivedAt && !['PENDING', 'COLLECTED', 'IN_TRANSIT'].includes(s.status);
      const list = [
        { code: 'registered', label: _tr('Зареєстровано'), done: true, when: this.registeredAt ? formatDateTime(this.registeredAt) : '' },
        { code: 'collected', label: _tr('Забрано'), done: collected, when: collected ? formatDateTime(s.collectedAt) : '', who: collected ? s.collectedByName : '' },
        { code: 'received', label: _tr('Прийнято'), done: received, when: received ? formatDateTime(s.receivedAt) : '', who: received ? s.receivedByName : '' }
      ];
      if (this.analyzer !== undefined) list.push({ code: 'analyzer', label: _tr('Прилад'), done: !!this.analyzer && received, when: this.analyzer || '' });
      const firstOpen = list.findIndex(x => !x.done);
      if (firstOpen >= 0 && s.status !== 'REJECTED') list[firstOpen].active = true;
      return list;
    }
  }
};
</script>
