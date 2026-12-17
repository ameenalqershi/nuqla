import 'dart:convert';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../proposals/proposal_controller.dart';

/// A vehicle category change that a second staff member must approve.
final class CategoryEditController extends ProposalController<VehicleCategory, VehicleCategoryInput> {
  CategoryEditController(super.auth, super.client);

  @override String get readPermission => 'cap-02.listCategories';
  @override String get requestPermission => 'cap-02.requestCategoryApproval';
  @override String get updatePermission => 'cap-02.updateCategory';
  @override String? requesterOf(VehicleCategory item) => item.pendingChange?.requesterId;
  @override VehicleCategoryInput? proposedOf(VehicleCategory item) => item.pendingChange?.input;
  @override VehicleCategoryInput valuesOf(VehicleCategory item) => categoryInput(item);
  @override String bodyOf(VehicleCategoryInput input) => jsonEncode(input.toJson());

  @override
  Future<bool> sendProposal(NuqlaClient api, VehicleCategory item, VehicleCategoryInput input, String key) async {
    final result = await api.requestCategoryApproval(id: item.id, idempotencyKey: key, ifMatch: '"${item.version}"', body: input);
    return result.resourceId == item.id && result.status == 'pending';
  }

  @override
  Future<bool> sendApproval(NuqlaClient api, VehicleCategory item, VehicleCategoryInput input) async {
    final result = await api.updateCategory(id: item.id, ifMatch: '"${item.version}"', body: input);
    return result.id == item.id && result.version == item.version + 1;
  }
}

VehicleCategoryInput categoryInput(VehicleCategory c) => VehicleCategoryInput(name: c.name, seats: c.seats, enabled: c.enabled,
    vehicleRequirements: c.vehicleRequirements);

/// Each changed value as one line: before, then after.
List<String> categoryDifferences(VehicleCategoryInput before, VehicleCategoryInput after) => [
  if (before.name != after.name) 'الاسم: من ${before.name} إلى ${after.name}',
  if (before.seats != after.seats) 'عدد الركاب: من ${before.seats} إلى ${after.seats}',
  if (before.enabled != after.enabled) after.enabled ? 'تفعيل الفئة' : 'إيقاف الفئة عن الحجوزات الجديدة',
  if (before.vehicleRequirements != after.vehicleRequirements)
    'المتطلبات: من ${before.vehicleRequirements ?? 'دون متطلبات'} إلى ${after.vehicleRequirements ?? 'دون متطلبات'}',
];
