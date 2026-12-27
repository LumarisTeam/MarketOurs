import { apiClient } from './apiClient';
import type { PublicUserProfileDto, UserDto } from '../types';

/** 只涉及当前学校的成员资料；登录标识与密码属于平台账号，见 accountService。 */
export const userService = {
  getPublicProfile: (id: string) =>
    apiClient.get<PublicUserProfileDto>(`/User/public/${id}`),

  getProfile: () =>
    apiClient.get<UserDto>('/User/profile'),

  /** avatar：附件地址；空字符串移除；null 保留。 */
  updateProfile: (data: { name: string; info: string; avatar: string | null }) =>
    apiClient.put<UserDto>('/User/profile', data),
};
