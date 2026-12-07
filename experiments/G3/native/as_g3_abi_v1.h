#ifndef ANIMUSPHERE_G3_ABI_V1_H
#define ANIMUSPHERE_G3_ABI_V1_H

#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

#define AS_G3_ABI_VERSION_V1     ((uint32_t)0x00010000U)

#define AS_G3_OP_DSYGVD          ((int32_t)1)
#define AS_G3_OP_DGGEVX_N        ((int32_t)2)
#define AS_G3_OP_DGGEV           ((int32_t)3)

#define AS_G3_MAX_ORDER          ((int32_t)240)
#define AS_G3_MAX_WORK_CAP_BYTES ((uint64_t)(16ULL * 1024ULL * 1024ULL))

#define AS_G3_RC_OK              ((int32_t)0)
#define AS_G3_RC_PARAM           ((int32_t)1)
#define AS_G3_RC_NONFINITE_OR_STRUCT ((int32_t)2)
#define AS_G3_RC_CAPACITY_OR_BUDGET  ((int32_t)3)
#define AS_G3_RC_ALLOC_FAILED    ((int32_t)4)
#define AS_G3_RC_QUERY_ANOMALY   ((int32_t)5)
#define AS_G3_RC_LAPACK_NONZERO  ((int32_t)6)
#define AS_G3_RC_INTERNAL        ((int32_t)7)

#if defined(_WIN32)
#  define AS_G3_CALL __cdecl
#  if defined(AS_G3_BUILDING_DLL)
#    define AS_G3_API __declspec(dllexport)
#  else
#    define AS_G3_API __declspec(dllimport)
#  endif
#else
#  define AS_G3_CALL
#  define AS_G3_API __attribute__((visibility("default")))
#endif

AS_G3_API uint32_t AS_G3_CALL as_g3_abi_v1(void);

AS_G3_API int32_t AS_G3_CALL as_g3_query_v1(
    int32_t op,
    int32_t n,
    int32_t ld,
    uint64_t work_cap_bytes,
    uint64_t *work_bytes,
    int32_t *info);

AS_G3_API int32_t AS_G3_CALL as_g3_run_v1(
    int32_t op,
    int32_t n,
    int32_t ld,
    const double *k,
    uint64_t k_count,
    const double *kg,
    uint64_t kg_count,
    uint64_t work_cap_bytes,
    double *out,
    uint64_t out_count,
    int32_t *ilo,
    int32_t *ihi,
    int32_t *info);

#ifdef __cplusplus
}
#endif

#endif /* ANIMUSPHERE_G3_ABI_V1_H */
