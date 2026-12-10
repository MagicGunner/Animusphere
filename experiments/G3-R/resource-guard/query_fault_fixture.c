/* Isolated verification fixture. Reuse all historical fault modes. */
#define as_g3_query_v1 historical_query
#include "../../G3/native/as_g3_abi_fault_fixture.c"
#undef as_g3_query_v1

AS_G3_API int32_t AS_G3_CALL as_g3_query_v1(int32_t op, int32_t n, int32_t ld,
    uint64_t cap, uint64_t *bytes, int32_t *info)
{
    int mode = read_fault_mode();
    if (mode == 40) {
        volatile size_t impossible = SIZE_MAX;
        void *allocation = malloc(impossible);
        if (allocation == NULL) {
            *bytes = 0;
            *info = INT32_MIN;
            return AS_G3_RC_ALLOC_FAILED;
        }
        free(allocation);
        return AS_G3_RC_INTERNAL;
    }
    if (mode == 41) {
#if defined(_WIN32)
        Sleep(5000);
#else
        sleep(5);
#endif
    }
    return historical_query(op, n, ld, cap, bytes, info);
}
