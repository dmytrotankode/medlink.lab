<template>
  <q-select :value="value" :options="options" emit-value map-options outlined dense :label="label" :loading="loading" v-bind="$attrs" @input="pick" />
</template>

<script>
export default {
  name: 'CourierSelect',
  inheritAttrs: false,
  props: {
    value: { type: String, default: '' },
    label: { type: String, default: 'Кур’єр *' }
  },
  data () {
    return { couriers: [], loading: false };
  },
  computed: {
    options () {
      const list = this.couriers.map(c => ({ label: c.fullName, value: c.fullName, phone: c.phone || '' }));
      if (this.value && !list.some(o => o.value === this.value)) list.unshift({ label: this.value, value: this.value, phone: '' });
      return list;
    }
  },
  async created () {
    this.loading = true;
    try {
      const list = await this.$api.couriers();
      this.couriers = Array.isArray(list) ? list : [];
    } catch (e) {
      this.couriers = [];
    } finally {
      this.loading = false;
    }
  },
  methods: {
    pick (name) {
      const courier = this.couriers.find(c => c.fullName === name);
      this.$emit('input', name || '');
      this.$emit('phone', courier ? (courier.phone || '') : '');
      this.$emit('employee', courier ? (courier.id || '') : '');
    }
  }
};
</script>
