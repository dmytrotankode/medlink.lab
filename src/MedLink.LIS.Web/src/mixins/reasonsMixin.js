export default {
  data () {
    return { rejectionReasonNames: [], cancelReasonNames: [] };
  },
  created () {
    this.loadReasonDictionaries();
  },
  methods: {
    async loadReasonDictionaries () {
      try {
        const [rej, can] = await Promise.all([
          this.$api.dictList('rejection-reasons', { isActive: true, pageSize: 200 }),
          this.$api.dictList('cancel-reasons', { isActive: true, pageSize: 200 })
        ]);
        this.rejectionReasonNames = ((rej && rej.items) || []).map(r => r.name);
        this.cancelReasonNames = ((can && can.items) || []).map(r => r.name);
      } catch (e) {
        this.rejectionReasonNames = [];
        this.cancelReasonNames = [];
      }
    }
  }
};
